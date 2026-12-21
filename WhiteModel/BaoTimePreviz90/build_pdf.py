"""包子时间_90秒剧情版剧本.pdf. The shot table comes from b9_timeline.py.

python build_pdf.py E:/project2/包子时间_90秒剧情版剧本.pdf
"""
import os
import subprocess
import sys
import tempfile

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import b9_timeline as TL  # noqa: E402


def table(head, rows, widths, cls=''):
    cg = ''.join('<col style="width:%s%%">' % w for w in widths)
    return '<table class="%s"><colgroup>%s</colgroup><thead><tr>%s</tr></thead><tbody>%s</tbody></table>' % (
        cls, cg, ''.join('<th>%s</th>' % h for h in head),
        ''.join(r if isinstance(r, str) else '<tr>' + ''.join('<td>%s</td>' % c for c in r) + '</tr>' for r in rows))


def sec(x):
    return ('%.1f' % x).rstrip('0').rstrip('.')


# ---- the pacing bar: excitement over time, one peak
LV = [(0, .12), (8, .10), (13, .30), (17, .34), (20, .26), (26, .46), (29, .40), (32, .56), (35, .42), (39, .48), (42, .28), (45, .08), (49, .12),
      (53, .36), (55.5, .86), (58, .80), (64.8, .84), (68, .78), (73.2, 1.0), (75, .62), (79, .34), (84, .42), (87.5, .26), (89, .40), (90, .20)]


def pacing():
    X, Y = lambda t: 10 + 700 * t / 90, lambda v: 92 - 78 * v
    pts = [(X(a), Y(v)) for a, v in LV]
    d = 'M%.1f %.1f' % pts[0]
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        m = (x0 + x1) / 2
        d += ' C%.1f %.1f %.1f %.1f %.1f %.1f' % (m, y0, m, y1, x1, y1)
    s = '<svg viewBox="0 0 720 142" width="100%">'
    s += '<rect x="%.1f" y="6" width="%.1f" height="90" fill="#f8e3d3"/>' % (X(55.5), X(73) - X(55.5))
    s += '<path d="%s L%.1f 96 L10 96 Z" fill="#f2dcae" opacity=".75"/><path d="%s" fill="none" stroke="#c9752d" stroke-width="2"/>' % (d, X(90), d)
    s += '<text x="%.1f" y="18" text-anchor="middle" class="b">唯一的高潮</text>' % X(63.5)
    for n, t, w in (('帮一', 16, 0), ('帮二', 26.5, 0), ('帮三', 32.5, 0), ('最低点', 45, 0), ('噗叽', 74.6, 0)):
        v = np_interp(t)
        s += '<text x="%.1f" y="%.1f" text-anchor="middle">%s</text>' % (X(t) + (12 if n == '噗叽' else 0), Y(v) - 8, n)
    for n, a, b in TL.MOVEMENTS:
        pk = a == 55.5
        s += '<rect x="%.1f" y="100" width="%.1f" height="18" rx="3" fill="%s"/>' % (X(a) + .8, X(b) - X(a) - 1.6, '#d9733f' if pk else '#e9e2d2')
        n = {'帮倒忙：擦桌 · 搬碗 · 面粉': '帮倒忙 ×3', '包子时间（唯一的高潮）': '包子时间'}.get(n, n)
        s += '<text x="%.1f" y="113" text-anchor="middle" fill="%s">%s</text>' % ((X(a) + X(b)) / 2, '#fff' if pk else '#444', n)
    for t in range(0, 91, 10):
        s += '<text x="%.1f" y="134" text-anchor="middle" class="g">%d秒</text>' % (min(X(t), 700) + (4 if t == 0 else 0), t)
    return s + '</svg>'


def np_interp(t):
    for (a, u), (b, v) in zip(LV, LV[1:]):
        if a <= t <= b:
            return u + (v - u) * (t - a) / (b - a)


shots = []
for n, a, b in TL.MOVEMENTS:
    shots.append('<tr class="mv%s"><td colspan="4">%s<span>%s–%s 秒</span></td></tr>' % (' pk' if a == 55.5 else '', n, sec(a), sec(b)))
    shots += [(q[0], '%s–%s' % (sec(q[1]), sec(q[2])), q[4], q[3]) for q in TL.SHOTS if a <= q[1] < b]

views = [
    ('开场<br>0–10 秒', '厨师擦碗，包子在旁边等', '厨师高高在上；那只手伸过来，却拿走了抹布', '低头擦碗；一低头，边上有个包子'),
    ('擦桌<br>10–20 秒', '包子滚过去，留下一排脚印', '天和桌子一直在翻；停下来，才看见自己的脚印', '擦一个，又多一个；最后包子跳上他的头'),
    ('碗塔<br>20–29.5 秒', '八只碗长了脚，厨师跟着扑', '头上顶着碗，看不见碗，只看见厨师的手伸来伸去', '碗自己在走；抬头，碗全在天上'),
    ('面粉<br>29.5–36.5 秒', '噗！厨师变成雪人', '眼前全白；白雾散开，上面有个雪人在瞪它', '伸手说“不要”，然后一片白，眨两下眼'),
    ('蒸笼<br>36.5–53.9 秒', '溜走、被抓、关起来，发现脚印', '从两腿中间钻过去；盖子合上，只剩一条缝', '追着一串脚印跑；关好包子，端菜出门，没看见脚下'),
    ('时间停住<br>55.5–73 秒', '完整看到包子怎么救人', '在碗和托盘之间弹，贴着地滚，最后抬头看着那个屁股', '<b>一片黑。他什么都不知道</b>'),
    ('噗叽<br>73–77.5 秒', '厨师坐下，托盘稳稳落进手里', '一黑，只听见客人在鼓掌', '一眨眼，四碗菜全在手里，一滴没洒'),
    ('被夸了<br>77.5–87.5 秒', '揭下包子饼，吹鼓，拍拍头', '被揭起来，看见厨师的脸；<b>那只手终于拍到自己头上</b>', '手里一张灰色的包子饼，吹一口气，它又圆了'),
]

BODY = f'''
<h1>《包子时间》90 秒剧情版 · 剧本</h1>
<p class="by">Faye · 2026 年 12 月 20 日 · 包子是主角，只有一个高潮；同一部片子可以选择从谁的眼睛看</p>

<h2>一句话故事</h2>
<p class="key">小包子只想被厨师夸一句，可它越帮越忙；直到厨师端着菜滑倒，它停住时间，把闯的祸全部补回来。</p>

<h2>故事</h2>
<p>饭馆开张第一天，厨师忙着擦碗。擦好一只，他满意地拍拍碗。包子看见了，也凑过头去等着，手却没有落下来。包子决定：我也要帮忙，帮了忙就会被夸。</p>
<p>它一连帮了三次倒忙。它学厨师擦桌子，用身体在桌上滚，留下一整排面粉脚印；它把八只碗一起顶在头上走，高兴得一弹，碗全飞上天；最后它跳进面粉袋，噗的一声，厨师变成了雪人。厨师去抓它，它以为在玩，一路跑一路印脚印，最后被关进空蒸笼。</p>
<p>蒸笼里很黑，只有一条缝。从缝里，它看见第一位客人坐下，看见厨师端着满满一托盘菜走出去，也看见厨师前面的地上，全是它自己留下的脚印。厨师踩中，人、托盘、四碗菜一起飞了起来。</p>
<p><b>包子按下头上的芽，时间停住了。</b>刚才帮倒忙的本事，这次一样样用对了：它会弹，就把四碗菜一只只弹回托盘；它会黏，就把地上的面粉滚干净，自己滚成一个灰包子。芽开始闪，时间快到了，厨师还悬在半空，下面没有垫子。包子左看看，右看看，自己躺了下去。</p>
<p>噗叽。托盘稳稳落进厨师手里，客人站起来鼓掌。厨师一脸茫然，从屁股底下揭出一张灰色的包子饼。他看看饼，看看干净的地板，明白了。他把包子吹鼓，拍拍它的头，把它放到自己的发髻上。</p>

<h2>人物和地方</h2>
{table(['谁 / 哪里', '样子', '在故事里做什么'], [
    ('包子（主角）', '巴掌大的小白包子，头上一根绿芽。芽就是它的心情：高兴立起来，难过垂下去', '想被夸。会弹、会黏、会停住时间；停住时间时，芽会慢慢没电'),
    ('厨师', '就是游戏里玩家扮演的年轻厨师', '忙，没注意到包子。他不坏，只是没看见'),
    ('客人', '第一位客人，一位老先生', '只做两件事：进门坐下，最后鼓掌'),
    ('厨房、走廊、大堂', '连在一起的一家小饭馆', '脚印从厨房一路印到大堂，所以厨师一定会踩到'),
], [17, 43, 40])}

<h2>节奏：只有一个高潮</h2>
<p>前面三次帮倒忙是笑点，一次比一次乱，但都很快收住；蒸笼里安静下来，是最低点；然后只有一次真正的高潮，就是时间停住。</p>
<figure>{pacing()}</figure>

<h2 class="np">分镜表（{len(TL.SHOTS)} 个镜头）</h2>
{table(['镜头', '时间（秒）', '发生什么', '镜头怎么拍'], shots, [7, 14, 52, 27], 'shots')}

<h2>可选视角：同一个故事，自己选从哪里看</h2>
<p>片子还是上面这部 90 秒，故事、长度、声音都不变。播放时下面有四个按钮，随时可以按，<b>按了只换眼睛，时间接着往下走</b>。不按，就是一部普通的动画片。</p>
{table(['按钮', '看到的是'], [
    ('影片视角（默认）', '导演安排好的镜头，也就是分镜表里的 26 个镜头'),
    ('包子视角', '包子眼睛里的世界：桌子像广场，厨师像巨人'),
    ('玩家视角', '厨师眼睛里的世界。游戏里玩家就是厨师，所以叫玩家视角'),
    ('自由视角', '镜头交给观众，想从哪个角度看都可以'),
], [24, 76])}
<p class="k">每一段，三个视角分别看到什么：</p>
{table(['段落', '影片视角', '包子视角', '玩家视角'], views, [15, 25, 32, 28])}
<p>最有意思的地方在时间停住的那 17 秒：选玩家视角，什么也看不到，一睁眼菜已经全回来了；换成包子视角，才知道是谁做的。同一件事，换一双眼睛，就是另一个故事。</p>
<p>这是一个构想：以后的动画、演出，观众也许可以自己决定站在谁的位置上看。</p>

<h2>技术放在哪里</h2>
<p>影片版用<b>假高斯</b>（在模型表面撒颜料点）。<b>可选视角版是真的高斯泼溅</b>：整部片子是一个约 78 万个高斯点的三维场景，由模型直接转换而来，网页里实时画出来，所以自由视角能随时拖动、从任何角度看。</p>
{table(['什么时候', '画面', '为什么这里要用'], [
    ('时间停住<br>55.5–73 秒', '整个饭馆变成一粒一粒的彩色颜料点，镜头绕着半空中的厨师转', '一眼就能看懂“时间停了”；只有包子、厨师、客人、托盘和菜还是完整的，眼睛知道该看谁'),
    ('切换视角的一瞬间', '镜头在高斯场景里从一双眼睛飞到另一双眼睛', '告诉观众：还是同一个时间、同一个地方，只是换了一双眼睛'),
], [22, 39, 39])}

<h2 class="np">同一个时刻，三双眼睛（预演画面）</h2>
<div class="vw"><span>影片视角</span><span>包子视角</span><span>玩家视角</span></div>
<img class="views" src="views.jpg">
<p class="cap">从上到下：被放进蒸笼 · 滑倒 · 时间停住 · 终于被拍头</p>

<h2>声音和屏幕上的字</h2>
{table(['段落', '声音'], [
    ('想被夸、帮倒忙', '厨房音乐，轻快；包子每跳一下“啵”一声。噗的一声以后，音乐停掉，只听见眨眼'),
    ('追跑、蒸笼', '追跑时音乐最快；盖上蒸笼，音乐全停，很安静'),
    ('时间停住', '“叮”的一声，外面的声音全部消失，只剩低低的一层嗡声，和包子自己的动静'),
    ('噗叽以后', '先是掌声；拍头的时候，音乐慢慢回来'),
    ('片名', '画面外：“嘀嘀！”……“哐当”。它又去帮忙了'),
], [22, 78])}
<p>人物不说话，只有“嘀嘀嘀”的声音。屏幕上的字很少：Opening Day（开张第一天）、System: Time Paused（系统：时间暂停）、System: Running Out…（系统：快撑不住了）、System: Time Resumed（时间继续），最后是片名 BAO TIME 包子时间。</p>
'''

CSS = '''
@page { size: A4; margin: 15mm 15mm 16mm;
  @bottom-right { content: counter(page) " / " counter(pages); font-family: "Microsoft YaHei"; font-size: 7.5pt; color: #9a9a9a; } }
html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
body { margin: 0; font-family: "Microsoft YaHei UI", "Microsoft YaHei", sans-serif; font-size: 10.5pt; line-height: 1.65; color: #222; }
h1 { font-size: 21pt; margin: 0 0 3pt; line-height: 1.3; }
.by { font-size: 8.5pt; color: #808080; margin: 0 0 9pt; }
h2 { font-size: 14pt; margin: 13pt 0 5pt; line-height: 1.3; break-after: avoid; }
h2.np { break-before: page; margin-top: 0; }
p { margin: 0 0 5pt; orphans: 3; widows: 3; }
.key { font-size: 12pt; font-weight: 700; background: #fbf1dd; border-radius: 4pt; padding: 7pt 10pt; }
.k { break-after: avoid; margin-top: 8pt; }
table { width: 100%; border-collapse: collapse; table-layout: fixed; font-size: 9pt; line-height: 1.5; margin: 6pt 0 8pt; }
th, td { border: .75pt solid #dedbd3; padding: 4pt 6pt; text-align: left; vertical-align: top; }
th { background: #f2f1ed; color: #5a5a5a; font-weight: 400; }
td:first-child { font-weight: 600; }
tr { break-inside: avoid; }
tr.mv { break-after: avoid; }
.shots td { padding: 3.2pt 6pt; }
.mv td { background: #f6ecd6; font-weight: 700; }
.mv.pk td { background: #d9733f; color: #fff; }
.mv span { font-weight: 400; margin-left: 8pt; }
thead { display: table-header-group; }
figure { margin: 4pt 0; break-inside: avoid; }
svg text { font: 10.5px "Microsoft YaHei UI"; }
svg .b { font-weight: 700; fill: #b4521f; } svg .g { fill: #909090; font-size: 9px; }
.vw { display: grid; grid-template-columns: 1fr 1fr 1fr; text-align: center; font-size: 9pt; color: #5a5a5a; margin: 4pt 0 2pt; }
.views { display: block; width: 100%; }
.cap { font-size: 8.5pt; color: #808080; text-align: center; margin-top: 2pt; }
'''
src = os.path.join(here, 'script.html')
open(src, 'w', encoding='utf-8').write('<!DOCTYPE html><html lang="zh-CN"><head><meta charset="utf-8"><title>《包子时间》90 秒剧情版剧本</title>'
                                       '<style>%s</style></head><body>%s</body></html>' % (CSS, BODY))
out = sys.argv[1]
edge = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
prof = os.path.join(tempfile.gettempdir(), 'bt_script_edgeprof')
r = subprocess.run([edge, '--headless=new', '--disable-gpu', '--no-pdf-header-footer', '--user-data-dir=' + prof, '--print-to-pdf=' + out,
                    'file:///' + src.replace('\\', '/')], capture_output=True, timeout=100)
print('edge exit', r.returncode, os.path.exists(out) and os.path.getsize(out))
