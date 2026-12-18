"""Rebuild 包子时间_一分钟动画剧本.pdf from the Claude Doc's HTML export.

python get_export.py                       # newest html export in the session logs -> doc.html
python build_pdf.py E:/project2/包子时间_一分钟动画剧本.pdf

doc.html has no picture for the pacing widget, so pacing.png (taken from the doc's PDF export) goes in its figure.
Layout: A4, 15 mm sides, Microsoft YaHei UI 10.5 pt body / 9 pt tables, the shot table and the 4th h2 each start a page.
"""
import re, subprocess, sys, os
here = os.path.dirname(os.path.abspath(__file__))
html = open(os.path.join(here, 'doc.html'), encoding='utf-8').read()
html = re.sub(r'<span data-atom="mention"[^>]*>[^<]*</span>', 'Faye', html)
html = html.replace('<figcaption>', '<img src="pacing.png" alt=""><figcaption>', 1)
css = """
@page { size: A4; margin: 15mm 15mm 16mm;
  @bottom-right { content: counter(page) " / " counter(pages); font-family: "Microsoft YaHei"; font-size: 7.5pt; color: #9a9a9a; } }
html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
body { margin: 0; font-family: "Microsoft YaHei UI", "Microsoft YaHei", sans-serif; font-size: 10.5pt; line-height: 1.65; color: #222; }
h1 { font-size: 21pt; font-weight: 700; margin: 0 0 3pt; line-height: 1.3; }
h1 + p { font-size: 8.5pt; color: #808080; margin: 0 0 9pt; }
h2 { font-size: 14pt; font-weight: 700; margin: 13pt 0 5pt; line-height: 1.3; }
p { margin: 0 0 5pt; }
ul { margin: 4pt 0 8pt; padding-left: 15pt; }
li { margin: 0 0 1.5pt; }
li p { margin: 0; }
table { width: 100%; border-collapse: collapse; table-layout: fixed; font-size: 9pt; line-height: 1.5; margin: 6pt 0 8pt; }
th, td { border: 0.75pt solid #dedbd3; padding: 4pt 6pt; text-align: left; vertical-align: top; }
th { background: #f2f1ed; color: #5a5a5a; font-weight: 400; }
td p, th p { margin: 0; }
tr { break-inside: avoid; }
thead { display: table-header-group; }
figure { margin: 6pt 0 2pt; }
figure img { display: block; width: 90%; margin: 0 auto; }
figcaption { font-size: 7.8pt; color: #8a8a8a; margin-top: 1pt; }
table:nth-of-type(2), h2:nth-of-type(4) { break-before: page; margin-top: 0; }
"""
widths = {1: [15, 27, 34, 24], 2: [10, 24, 44, 22], 3: [20, 20, 60], 4: [12, 54, 34]}
for t, ws in widths.items():
    for i, w in enumerate(ws, 1):
        css += 'table:nth-of-type(%d) th:nth-child(%d) { width: %d%%; }\n' % (t, i, w)
page = ('<!DOCTYPE html><html lang="zh-CN"><head><meta charset="utf-8"><title>《包子时间》一分钟动画剧本</title>'
        '<style>%s</style></head><body>%s</body></html>') % (css, html)
src = os.path.join(here, 'script.html')
open(src, 'w', encoding='utf-8').write(page)
out = sys.argv[1]
edge = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
prof = os.path.join(__import__('tempfile').gettempdir(), 'bt_script_edgeprof')     # Edge's own profile, kept out of the project
r = subprocess.run([edge, '--headless=new', '--disable-gpu', '--no-pdf-header-footer', '--user-data-dir=' + prof,
                    '--print-to-pdf=' + out, 'file:///' + src.replace('\\', '/')], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=120)
print('edge exit', r.returncode, os.path.exists(out) and os.path.getsize(out))
