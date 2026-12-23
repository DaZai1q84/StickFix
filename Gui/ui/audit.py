"""Audit index.html: class coverage, duplicate rules, i18n coverage.

The layout broke twice because one CSS class name was defined for two
different elements (.field and .bar). Rule 2 below is what catches that.
"""

import re
import sys

path = sys.argv[1] if len(sys.argv) > 1 else "index.html"
s = open(path, encoding="utf-8").read()

css = s.split("<style>")[1].split("</style>")[0]
body = s.split("<body>")[1].split("<script>")[0]
js = s.split("<script>")[1].split("</script>")[0]

problems = []

# ---------- split css into (selector, body) rules ----------
rules = []
for m in re.finditer(r"([^{}]+)\{([^{}]*)\}", css):
    sel = " ".join(m.group(1).split())
    if sel:
        rules.append((sel, m.group(2)))

# ---------- classes used ----------
used = set()
for m in re.finditer(r'class="([^"]+)"', body):
    used |= set(m.group(1).split())
used |= set(re.findall(r"classList\.(?:toggle|add|remove)\('([a-z-]+)'", js))
used |= set(re.findall(r"className\s*=\s*'([^']+)'", js))
for extra in used.copy():
    used |= set(extra.split())

# ---------- classes referenced in any selector ----------
referenced = set()
for sel, _ in rules:
    referenced |= set(re.findall(r"\.([a-zA-Z][\w-]*)", sel))

missing = sorted(c for c in used if c not in referenced)
if missing:
    problems.append(f"used but never styled : {missing}")

# ---------- duplicate rules: same class-set defined twice with different bodies ----------
by_classset = {}
for sel, decl in rules:
    classes = frozenset(re.findall(r"\.([a-zA-Z][\w-]*)", sel))
    if not classes:
        continue
    for c in classes:
        by_classset.setdefault(c, []).append((sel, " ".join(decl.split())))

dupes = []
for c, lst in by_classset.items():
    # a class may legitimately appear in several rules (e.g. .row and .row .t)
    # but if the SAME exact selector repeats, that is a real conflict
    seen = {}
    for sel, decl in lst:
        key = sel
        if key in seen and seen[key] != decl:
            dupes.append(f"{c}: selector '{sel}' defined twice with different rules")
        seen[key] = decl
if dupes:
    problems.append("conflicting rules : " + "; ".join(sorted(set(dupes))))

# ---------- bare tag rules that would also match elements we tag with a class ----------
HTML_TAGS = {
    "a",
    "b",
    "body",
    "button",
    "div",
    "dl",
    "dt",
    "dd",
    "h1",
    "h2",
    "header",
    "html",
    "i",
    "input",
    "label",
    "li",
    "line",
    "main",
    "p",
    "span",
    "svg",
    "table",
    "td",
    "th",
    "tr",
    "ul",
}
for sel, _ in rules:
    bare = sel.strip()
    if bare in HTML_TAGS and bare in referenced:
        problems.append(f"bare tag rule '{bare}' also used as a class name")

# ---------- css structural integrity ----------
# An orphaned fragment (a rule whose opening brace was deleted) makes the
# browser mis-parse every rule after it, silently breaking the layout.
if css.count("{") != css.count("}"):
    problems.append(
        f"css brace mismatch: {css.count('{')} open vs {css.count('}')} close"
    )

css_lines = css.splitlines()
depth = 0
for i, line in enumerate(css_lines, start=1):
    stripped = line.strip()
    # track brace depth across the whole stylesheet
    opens = line.count("{")
    closes = line.count("}")
    if depth == 0 and stripped and not stripped.startswith(("/*", "*", "--")):
        # we are outside any rule: a declaration here is an orphan fragment
        if (
            stripped.endswith(";")
            and ":" in stripped
            and not stripped.endswith("{")
            and not stripped.startswith("@")
            and "{" not in stripped
        ):
            problems.append(f"css orphan declaration at line {i}: {stripped[:60]}")
    depth += opens - closes

# ---------- javascript: every called handler must be defined ----------
called = set(re.findall(r"(on[A-Z][A-Za-z0-9_]+)[ ]*[(]", js))
defined = set(re.findall(r"function\s+(\w+)\s*\(", js))
undefined = sorted(c for c in called if c not in defined)
if undefined:
    problems.append(f"js handler called but not defined : {undefined}")

# ---------- javascript: every referenced element id must exist ----------
ids_in_html = set(re.findall(r'id="([^"]+)"', s))
refs = set(re.findall(r"\$\('([^']+)'\)", js))
missing_ids = sorted(r for r in refs if r not in ids_in_html)
if missing_ids:
    problems.append(f"js references missing element id : {missing_ids}")

# ---------- i18n ----------
keys_used = set(re.findall(r'data-i18n="([^"]+)"', s))


def dict_keys(name):
    m = re.search(name + r":\s*\{(.*?)\n    \}", js, re.S)
    return set(re.findall(r"(\w+):\s*'", m.group(1))) if m else set()


zh, en = dict_keys("zh"), dict_keys("en")
if keys_used - zh:
    problems.append(f"i18n missing in zh : {sorted(keys_used - zh)}")
if keys_used - en:
    problems.append(f"i18n missing in en : {sorted(keys_used - en)}")
if zh != en:
    problems.append(
        f"i18n dict mismatch : zh-only={sorted(zh - en)} en-only={sorted(en - zh)}"
    )

print(f"rules={len(rules)} classes_used={len(used)} i18n={len(keys_used)}")
if problems:
    print("\nPROBLEMS:")
    for p in problems:
        print("  -", p)
    sys.exit(1)
print("\nOK - no problems")
