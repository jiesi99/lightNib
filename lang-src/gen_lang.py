# 由 strings.txt 產生 lang/*.ini（UTF-8 with BOM）。用法：python3 gen_lang.py
import os, hashlib
here = os.path.dirname(os.path.abspath(__file__))
src = os.path.join(here, 'strings.txt')
out = os.path.join(here, '..', 'lang')
codes = ['zh-TW', 'zh-CN', 'en', 'ja', 'ko', 'de', 'fr']
names = {'zh-TW': '正體中文', 'zh-CN': '简体中文', 'en': 'English', 'ja': '日本語', 'ko': '한국어', 'de': 'Deutsch', 'fr': 'Français'}
rows = []
for line in open(src, encoding='utf-8'):
    line = line.rstrip('\n')
    if not line or line.startswith('#'): continue
    p = line.split('§'); assert len(p) == 8, line
    rows.append(p)
head = """; LightNib language file / 語言檔
; Make your own: copy en.ini, rename it (e.g. es.ini), change Name below and translate the values.
; 自製語言：複製 en.ini 改檔名（例如 es.ini），修改下面的 Name 並翻譯等號右邊的文字。
; {0} {1} = placeholders, keep them. \\n = new line. & before a letter = menu access key.
; Missing keys fall back to English. 沒寫到的項目會顯示英文。
"""
os.makedirs(out, exist_ok=True)
for i, c in enumerate(codes):
    body = []
    prev = None
    for p in rows:
        grp = p[0].split('.')[0]
        if prev and grp != prev: body.append('')
        prev = grp
        body.append(p[0] + '=' + p[i + 1])
    # Checksum：[Strings] 區段的 MD5。程式用它判斷檔案有沒有被使用者改過，沒改過的會在新版自動更新。
    checksum = hashlib.md5('\n'.join(body).encode('utf-8')).hexdigest()
    lines = [head, '[Language]', 'Name=' + names[c], 'Code=' + c, 'Checksum=' + checksum, '', '[Strings]'] + body
    with open(os.path.join(out, c + '.ini'), 'w', encoding='utf-8-sig', newline='\r\n') as f:
        f.write('\n'.join(lines) + '\n')
print('ok', len(rows))
