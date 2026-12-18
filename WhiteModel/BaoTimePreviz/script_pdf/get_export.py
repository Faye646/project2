"""Save the newest Claude Docs html export (the inline bytes_b64 of an export call) found in this project's session logs as doc.html.

Export the doc first in the session (export, format html); then: python get_export.py [words that must be in it ...]
"""
import base64, glob, os, re, sys
here = os.path.dirname(os.path.abspath(__file__))
logs = sorted(glob.glob(os.path.expanduser(r'~\.claude\projects\E--project2\*.jsonl')), key=os.path.getmtime)
last = None
for fn in logs[-3:]:
    with open(fn, encoding='utf-8') as f:
        for line in f:
            if 'bytes_b64' in line and 'html-w1' in line:
                m = re.findall(r'bytes_b64\\*"\s*:\s*\\*"([A-Za-z0-9+/=]+)', line)
                if m:
                    last = m[-1]
if last is None:
    sys.exit('no html export found in ' + ', '.join(logs[-3:]))
html = base64.b64decode(last).decode('utf-8')
open(os.path.join(here, 'doc.html'), 'w', encoding='utf-8').write(html)
for k in sys.argv[1:]:
    print(k, k in html)
print('doc.html', len(html), 'chars')
