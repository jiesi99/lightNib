# 產生 helpers/Symbols.ini、helpers/Emoji.ini（UTF-8 with BOM）。用法：python3 gen_helpers.py
# 表情會用 emoji 套件（pip install emoji）檢查：只收「完整形式」(fully-qualified)、Emoji 版本 ≤ MAX_EMOJI_VERSION。
import os, sys
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, '..', 'helpers')
CODES = ['zh-TW', 'zh-CN', 'en', 'ja', 'ko', 'de', 'fr']
MAX_EMOJI_VERSION = 15.0

# (代號, [7 種語言名稱], 項目字串（空白分隔）)
SYMBOLS = [
 ('Arrows', ['箭頭','箭头','Arrows','矢印','화살표','Pfeile','Flèches'],
  '↑ ↓ ← → ↖ ↗ ↙ ↘ ↔ ↕ ⇧ ⇩ ⇦ ⇨ ⇑ ⇓ ⇐ ⇒ ⇔ ⇕ ➔ ➜ ➤ ➢ ➥ ➦ ⟵ ⟶ ⟷ ↺ ↻ ↶ ↷ ↵ ↳ ↰ ↱ ⤴ ⤵ ▲ ▼ ◀ ▶ △ ▽ ◁ ▷ ▴ ▾ ◂ ▸'),
 ('Numbers', ['序號','序号','Numbers','番号','번호','Nummern','Numéros'],
  'Ⅰ Ⅱ Ⅲ Ⅳ Ⅴ Ⅵ Ⅶ Ⅷ Ⅸ Ⅹ Ⅺ Ⅻ ⅰ ⅱ ⅲ ⅳ ⅴ ⅵ ⅶ ⅷ ⅸ ⅹ '
  '① ② ③ ④ ⑤ ⑥ ⑦ ⑧ ⑨ ⑩ ⑪ ⑫ ⑬ ⑭ ⑮ ⑯ ⑰ ⑱ ⑲ ⑳ '
  '⑴ ⑵ ⑶ ⑷ ⑸ ⑹ ⑺ ⑻ ⑼ ⑽ ⑾ ⑿ ⒀ ⒁ ⒂ ⒃ ⒄ ⒅ ⒆ ⒇ '
  '⒈ ⒉ ⒊ ⒋ ⒌ ⒍ ⒎ ⒏ ⒐ ⒑ ❶ ❷ ❸ ❹ ❺ ❻ ❼ ❽ ❾ ❿ '
  '㈠ ㈡ ㈢ ㈣ ㈤ ㈥ ㈦ ㈧ ㈨ ㈩ ㊀ ㊁ ㊂ ㊃ ㊄ ㊅ ㊆ ㊇ ㊈ ㊉ Ⓐ Ⓑ Ⓒ Ⓓ Ⓔ Ⓕ ⓐ ⓑ ⓒ ⓓ ⓔ ⓕ'),
 ('Math', ['數學','数学','Math','数学','수학','Mathematik','Maths'],
  '＋ － × ÷ ± ∓ ＝ ≠ ≈ ≒ ≡ ＜ ＞ ≤ ≥ ≦ ≧ ≪ ≫ ∞ √ ∛ ∜ ∑ ∏ ∫ ∬ ∮ ∂ ∆ ∇ ∀ ∃ ∈ ∉ ⊂ ⊃ ⊆ ⊇ ∪ ∩ ∧ ∨ ¬ ∴ ∵ ∠ ⊥ ∥ ∟ ⊿ ∝ ∅ π ° ′ ″ ‰ ‱ '
  '½ ⅓ ⅔ ¼ ¾ ⅛ ⁰ ¹ ² ³ ⁴ ⁵ ⁶ ⁷ ⁸ ⁹ ⁺ ⁻ ⁿ ₀ ₁ ₂ ₃ ₄ ₅ ₆ ₇ ₈ ₉'),
 ('Brackets', ['括號引號','括号引号','Brackets','括弧','괄호','Klammern','Parenthèses'],
  '「」 『』 【】 〔〕 〈〉 《》 （） ［］ ｛｝ 〖〗 〘〙 “” ‘’ «» ‹› ⟨⟩ ⌈⌉ ⌊⌋ '
  '「 」 『 』 【 】 〔 〕 〈 〉 《 》 （ ） ［ ］ ｛ ｝ 〖 〗 “ ” ‘ ’ « » ＂ ＇ 〝 〞'),
 ('Punctuation', ['標點','标点','Punctuation','句読点','문장 부호','Satzzeichen','Ponctuation'],
  '、 。 ， ． ； ： ？ ！ … ‥ — ― – ～ 〜 · • ‧ ・ ‵ ′ ¡ ¿ § ¶ † ‡ ※ 〃 々 〆 〒 ﹏ ﹋ ＿ ‖ ¦ ＃ ＆ ＊ ＠ ＼ ／ ｜ ＾ ¨ ˙ ´ ｀'),
 ('Shapes', ['圖形','图形','Shapes','図形','도형','Formen','Formes'],
  '○ ● ◎ ◯ ◉ ◌ ◐ ◑ ◒ ◓ □ ■ ▢ ▣ ▤ ▥ ▦ ▧ ▨ ▩ ◇ ◆ ◈ ◊ ☆ ★ ✦ ✧ ✩ ✪ ✫ ✬ ✭ ✮ ✯ ✰ '
  '♡ ♥ ♢ ♦ ♤ ♠ ♧ ♣ ▪ ▫ ▬ ▭ ▮ ▯ ▰ ▱ ◢ ◣ ◤ ◥ ◸ ◹ ◺ ◿ ⬟ ⬢ ⬣ ⬠ ⬡ ░ ▒ ▓ █'),
 ('Units', ['單位貨幣','单位货币','Units & currency','単位・通貨','단위·통화','Einheiten & Währung','Unités et devises'],
  '℃ ℉ ° Å µ Ω ㎎ ㎏ ㎜ ㎝ ㎞ ㎡ ㎥ ㏄ ㎖ ㎘ ㏊ ㎾ ㎐ ㎑ ㎒ ㎳ ㏕ ㏎ № ℡ ™ © ® ℗ ℠ '
  '$ ¢ £ ¥ € ₩ ₹ ₽ ₺ ฿ ₫ ₱ ₪ ₴ ₦ ₿ ¤ ＄ ￠ ￡ ￥ ￦'),
 ('Greek', ['希臘字母','希腊字母','Greek','ギリシャ文字','그리스 문자','Griechisch','Grec'],
  'α β γ δ ε ζ η θ ι κ λ μ ν ξ ο π ρ σ ς τ υ φ χ ψ ω Α Β Γ Δ Ε Ζ Η Θ Ι Κ Λ Μ Ν Ξ Ο Π Ρ Σ Τ Υ Φ Χ Ψ Ω'),
 ('Zhuyin', ['注音','注音','Zhuyin','注音符号','주음부호','Zhuyin','Zhuyin'],
  'ㄅ ㄆ ㄇ ㄈ ㄉ ㄊ ㄋ ㄌ ㄍ ㄎ ㄏ ㄐ ㄑ ㄒ ㄓ ㄔ ㄕ ㄖ ㄗ ㄘ ㄙ ㄧ ㄨ ㄩ ㄚ ㄛ ㄜ ㄝ ㄞ ㄟ ㄠ ㄡ ㄢ ㄣ ㄤ ㄥ ㄦ ˙ ˊ ˇ ˋ'),
 ('BoxDrawing', ['框線','框线','Box drawing','罫線','괘선','Rahmenlinien','Traits'],
  '─ │ ┌ ┐ └ ┘ ├ ┤ ┬ ┴ ┼ ━ ┃ ┏ ┓ ┗ ┛ ┣ ┫ ┳ ┻ ╋ ═ ║ ╔ ╗ ╚ ╝ ╠ ╣ ╦ ╩ ╬ ╭ ╮ ╯ ╰ ╱ ╲ ╳ ┄ ┆ ┈ ┊ '
  '▁ ▂ ▃ ▄ ▅ ▆ ▇ █ ▏ ▎ ▍ ▌ ▋ ▊ ▉ ▔ ▕'),
 ('Others', ['其他','其他','Others','その他','기타','Sonstige','Autres'],
  '✓ ✔ ✗ ✘ ╳ ☐ ☑ ☒ ⊙ ⊕ ⊗ ⊘ ♀ ♂ ☎ ☏ ✉ ✆ ☀ ☁ ☂ ☃ ☼ ☾ ☽ ♨ ❄ ❅ ❆ ✿ ❀ ❁ ✾ ♪ ♫ ♬ ♩ ♭ ♯ '
  '☞ ☜ ☝ ☟ ✌ ✍ ✎ ✏ ✐ ✂ ⌘ ⌥ ⌫ ⏎ ⎋ ⌨ ♲ ♻ ☯ ☮ ⚐ ⚑ ✈ ⚠ ☢ ☣ ⚡ ⌛ ⌚'),
]

EMOJI = [
 ('Faces', ['表情','表情','Smileys','顔','표정','Gesichter','Visages'],
  '😀 😃 😄 😁 😆 😅 🤣 😂 🙂 🙃 😉 😊 😇 🥰 😍 🤩 😘 😗 😚 😙 😋 😛 😜 🤪 😝 🤑 🤗 🤭 🤫 🤔 🤐 🤨 😐 😑 😶 😏 😒 🙄 😬 😌 😔 😪 🤤 😴 '
  '😷 🤒 🤕 🤢 🤮 🤧 🥵 🥶 🥴 😵 🤯 🤠 🥳 😎 🤓 🧐 😕 😟 🙁 😮 😯 😲 😳 🥺 🥹 😦 😧 😨 😰 😥 😢 😭 😱 😖 😣 😞 😓 😩 😫 🥱 😤 😡 😠 🤬 '
  '😈 👿 💀 💩 🤡 👻 👽 🤖 😺 😸 😹 😻 😼 😽 🙀 😿 😾 🙈 🙉 🙊 🫠 🫡 🫣 🫢'),
 ('Gestures', ['手勢','手势','Gestures','手','손짓','Gesten','Gestes'],
  '👋 🤚 🖐 ✋ 🖖 👌 🤌 🤏 ✌ 🤞 🫰 🤟 🤘 🤙 👈 👉 👆 🖕 👇 ☝ 🫵 👍 👎 ✊ 👊 🤛 🤜 👏 🙌 🫶 👐 🤲 🤝 🙏 ✍ 💅 🤳 💪 🦾 '
  '👀 👁 👂 👃 👄 🫦 🦷 👅 🧠 🫀 🦶 🦵 🫱 🫲'),
 ('People', ['人物','人物','People','人','사람','Menschen','Personnes'],
  '👶 🧒 👦 👧 🧑 👱 👨 👩 🧔 👴 👵 🧓 🙍 🙎 🙅 🙆 💁 🙋 🧏 🙇 🤦 🤷 '
  '🧑‍⚕️ 🧑‍🎓 🧑‍🏫 🧑‍⚖️ 🧑‍🌾 🧑‍🍳 🧑‍🔧 🧑‍🏭 🧑‍💼 🧑‍🔬 🧑‍💻 🧑‍🎤 🧑‍🎨 🧑‍✈️ 🧑‍🚀 🧑‍🚒 👮 🕵 💂 👷 🤴 👸 👳 👲 🧕 🤵 👰 🤰 🤱 '
  '👼 🎅 🤶 🦸 🦹 🧙 🧚 🧛 🧜 🧝 🧞 🧟 💆 💇 🚶 🧍 🧎 🏃 💃 🕺 👯 🧖 🧗 🏇 ⛷ 🏂 🏌 🏄 🚣 🏊 ⛹ 🏋 🚴 🤸 🧘 '
  '👭 👫 👬 💏 💑 👪 🗣 👤 👥 🫂 👣'),
 ('Animals', ['動物','动物','Animals','動物','동물','Tiere','Animaux'],
  '🐶 🐱 🐭 🐹 🐰 🦊 🐻 🐼 🐻‍❄️ 🐨 🐯 🦁 🐮 🐷 🐽 🐸 🐵 🐔 🐧 🐦 🐤 🐣 🦆 🦅 🦉 🦇 🐺 🐗 🐴 🦄 🐝 🐛 🦋 🐌 🐞 🐜 🦟 🦗 🕷 🦂 '
  '🐢 🐍 🦎 🦖 🦕 🐙 🦑 🦐 🦞 🦀 🐡 🐠 🐟 🐬 🐳 🐋 🦈 🦭 🐊 🐅 🐆 🦓 🦍 🦧 🐘 🦛 🦏 🐪 🐫 🦒 🦘 🐃 🐂 🐄 🐎 🐖 🐏 🐑 🦙 🐐 🦌 '
  '🐕 🐩 🦮 🐈 🐈‍⬛ 🐓 🦃 🦚 🦜 🦢 🦩 🕊 🐇 🦝 🦨 🦡 🦫 🦦 🦥 🐁 🐀 🐿 🦔 🐾 🐉 🐲'),
 ('Plants', ['植物','植物','Plants','植物','식물','Pflanzen','Plantes'],
  '🌵 🎄 🌲 🌳 🌴 🪵 🌱 🌿 ☘ 🍀 🎍 🪴 🎋 🍃 🍂 🍁 🍄 🌾 💐 🌷 🌹 🥀 🌺 🌸 🌼 🌻 🪷 🪻 🪹 🪺'),
 ('Nature', ['自然','自然','Nature','自然','자연','Natur','Nature'],
  '🌍 🌎 🌏 🌐 🗺 🏔 ⛰ 🌋 🗻 🏕 🏖 🏜 🏝 🏞 🌅 🌄 🌠 🎇 🎆 🌇 🌆 🏙 🌃 🌌 🌉 🌁 '
  '🌞 🌝 🌛 🌜 🌚 🌕 🌖 🌗 🌘 🌑 🌒 🌓 🌔 🌙 🪐 ⭐ 🌟 ✨ ⚡ ☄ 💥 🔥 🌪 🌈 ☀ 🌤 ⛅ 🌥 ☁ 🌦 🌧 ⛈ 🌩 🌨 ❄ ☃ ⛄ 🌬 💨 💧 💦 🌊 🌫 ☔ ☂'),
 ('Food', ['食物','食物','Food','食べ物','음식','Essen','Nourriture'],
  '🍏 🍎 🍐 🍊 🍋 🍌 🍉 🍇 🍓 🫐 🍈 🍒 🍑 🥭 🍍 🥥 🥝 🍅 🍆 🥑 🥦 🥬 🥒 🌶 🫑 🌽 🥕 🧄 🧅 🥔 🍠 🥐 🥯 🍞 🥖 🥨 🧀 🥚 🍳 🧈 🥞 🧇 🥓 🥩 🍗 🍖 '
  '🌭 🍔 🍟 🍕 🥪 🌮 🌯 🥗 🥘 🍝 🍜 🍲 🍛 🍣 🍱 🥟 🍤 🍙 🍚 🍘 🍥 🥠 🥮 🍢 🍡 🍧 🍨 🍦 🥧 🧁 🍰 🎂 🍮 🍭 🍬 🍫 🍿 🍩 🍪 🌰 🥜 🍯'),
 ('Drinks', ['飲料','饮料','Drinks','飲み物','음료','Getränke','Boissons'],
  '🥛 🍼 ☕ 🫖 🍵 🧃 🥤 🧋 🍶 🍺 🍻 🥂 🍷 🥃 🍸 🍹 🧉 🍾 🧊 🥄 🍴 🍽 🥣 🥡 🥢 🧂 🫗'),
 ('Activities', ['活動','活动','Activities','活動','활동','Aktivitäten','Activités'],
  '⚽ 🏀 🏈 ⚾ 🥎 🎾 🏐 🏉 🥏 🎱 🪀 🏓 🏸 🏒 🏑 🥍 🏏 🪃 🥅 ⛳ 🪁 🏹 🎣 🤿 🥊 🥋 🎽 🛹 🛼 🛷 ⛸ 🥌 🎿 🏆 🥇 🥈 🥉 🏅 🎖 🏵 🎗 🎫 🎟 '
  '🎪 🎭 🎨 🎬 🎤 🎧 🎼 🎹 🥁 🪘 🎷 🎺 🪗 🎸 🪕 🎻 🎲 ♟ 🎯 🎳 🎮 🎰 🧩 🎉 🎊 🎈 🎁 🎀 🎃 🎄 🎆 🎇 🧨 🎏 🎐 🎑 🧧'),
 ('Travel', ['交通','交通','Transport','乗り物','교통','Verkehr','Transports'],
  '🚗 🚕 🚙 🚌 🚎 🏎 🚓 🚑 🚒 🚐 🛻 🚚 🚛 🚜 🏍 🛵 🚲 🛴 🛺 🚨 🚔 🚍 🚘 🚖 🚡 🚠 🚟 🚃 🚋 🚞 🚝 🚄 🚅 🚈 🚂 🚆 🚇 🚊 🚉 '
  '✈ 🛫 🛬 🛩 💺 🛰 🚀 🛸 🚁 🛶 ⛵ 🚤 🛥 🛳 ⛴ 🚢 ⚓ 🛟 ⛽ 🚧 🚦 🚥 🚏 🛣 🛤 🗺 🧭 🛞'),
 ('Buildings', ['建築','建筑','Buildings','建物','건물','Gebäude','Bâtiments'],
  '🏠 🏡 🏘 🏚 🏗 🏭 🏢 🏬 🏣 🏤 🏥 🏦 🏨 🏪 🏫 🏩 💒 🏛 ⛪ 🕌 🕍 🛕 🕋 ⛩ 🏯 🏰 🗼 🗽 🗿 ⛲ ⛺ 🎠 🎡 🎢 🏟 🌁 🌉 🗾 🛖 🧱 🪨'),
 ('Office', ['辦公','办公','Office','オフィス','사무','Büro','Bureau'],
  '💻 🖥 🖨 ⌨ 🖱 🖲 💽 💾 💿 📀 📱 📲 ☎ 📞 📟 📠 🔋 🔌 📷 📸 📹 🎥 📽 🎞 📺 📻 🎙 '
  '📒 📓 📔 📕 📗 📘 📙 📚 📖 🔖 🏷 📄 📃 📑 🧾 📊 📈 📉 🗒 🗓 📆 📅 🗃 🗳 🗄 📋 📁 📂 🗂 🗞 📰 '
  '✏ ✒ 🖋 🖊 🖌 🖍 📝 📌 📍 📎 🖇 📏 📐 ✂ 🗑 🔒 🔓 🔏 🔐 🔑 🗝 ✉ 📧 📨 📩 📤 📥 📦 📫 📮 🪟'),
 ('Daily', ['生活','生活','Daily life','生活','생활','Alltag','Quotidien'],
  '⏰ ⌚ ⏱ ⏲ 🕰 ⌛ ⏳ 💡 🔦 🕯 🧯 🛢 💸 💵 💴 💶 💷 💰 💳 💎 ⚖ 🧰 🔧 🔨 ⚒ 🛠 ⛏ 🔩 ⚙ 🧲 🔫 💣 🔪 🗡 🛡 '
  '💊 💉 🩹 🩺 🌡 🧹 🧺 🧻 🚽 🚿 🛁 🧼 🪥 🧽 🪒 🛎 🔑 🚪 🪑 🛋 🛏 🖼 🪞 🛒 🎁 '
  '👓 🕶 🥽 👔 👕 👖 🧣 🧤 🧥 🧦 👗 👘 👙 👚 👛 👜 👝 🎒 👞 👟 🥾 👠 👡 👢 👑 👒 🎩 🎓 🧢 ⛑ 💄 💍 🌂'),
 ('Symbols', ['符號','符号','Symbols','記号','기호','Symbole','Symboles'],
  '❤ 🧡 💛 💚 💙 💜 🖤 🤍 🤎 💔 ❣ 💕 💞 💓 💗 💖 💘 💝 💟 ☮ ✝ ☪ 🕉 ☸ ✡ 🔯 ☯ ☦ 🛐 ⚛ ☢ ☣ 📴 📳 '
  '⛔ 🚫 ❌ ⭕ 🛑 📛 💯 ⚠ 🚸 ❗ ❕ ❓ ❔ ‼ ⁉ ✅ ☑ ✔ ✖ ➕ ➖ ➗ ♾ 💲 💱 ©️ ®️ ™️ 🆗 🆕 🆓 🆒 🆙 🆘 🆚 🔝 🔜 🔙 🔛 🔚 '
  '⬆ ↗ ➡ ↘ ⬇ ↙ ⬅ ↖ ↕ ↔ ↩ ↪ ⤴ ⤵ 🔃 🔄 ▶ ⏸ ⏯ ⏹ ⏺ ⏭ ⏮ ⏩ ⏪ ⏫ ⏬ ◀ 🔼 🔽 🔀 🔁 🔂 🔇 🔈 🔉 🔊 🔔 🔕 '
  '♈ ♉ ♊ ♋ ♌ ♍ ♎ ♏ ♐ ♑ ♒ ♓ 0⃣ 1⃣ 2⃣ 3⃣ 4⃣ 5⃣ 6⃣ 7⃣ 8⃣ 9⃣ 🔟 #⃣ *⃣'),
 ('Signs', ['象徵','象征','Markers','しるし','표시','Markierungen','Repères'],
  '🚩 🏁 🏳 🏴 🏳️‍🌈 🎌 🔴 🟠 🟡 🟢 🔵 🟣 🟤 ⚫ ⚪ 🟥 🟧 🟨 🟩 🟦 🟪 🟫 ⬛ ⬜ 🔶 🔷 🔸 🔹 🔺 🔻 💠 🔘 🔳 🔲 '
  '📌 📍 🔖 🏷 ⚙ 🪄 🔮 🧿 🪬 🎯 🗝 🔱 ⚜ 🔰 ♻ ✳ ✴ ❇ 〽 ➰ ➿ 🌀 💤 💢 💬 💭 🗯 🗨 ♠ ♥ ♦ ♣ 🃏 🀄 🎴'),
 ('Others', ['其他','其他','Others','その他','기타','Sonstige','Autres'],
  '🔍 🔎 ⭐ 🌟 ✨ 💫 👀 💬 💭 💡 🔥 💯 🎉 👍 👏 🙏 ❤ 😊 😂 🥲 🤔 👌 ✅ ❌ ⚡ 🌈 🍀 🎵 🎶 📣 📢 🔔 ⏳ 🆕 🆗 🎈 🎁 🏆 🚀 🎯 💪'),
]

def write(name, header, sections):
    lines = header + ['']
    for sid, names, items in sections:
        lines.append('[' + sid + ']')
        lines.append('Name=' + names[2])
        for c, n in zip(CODES, names): lines.append('Name.' + c + '=' + n)
        # 每行最多 20 個，方便手動編輯
        for i in range(0, len(items), 20): lines.append('Items=' + ' '.join(items[i:i + 20]))
        lines.append('')
    with open(os.path.join(out, name), 'w', encoding='utf-8-sig', newline='\r\n') as f:
        f.write('\n'.join(lines))

def dedupe(items):
    seen, r = set(), []
    for it in items:
        if it not in seen: seen.add(it); r.append(it)
    return r

def check_emoji(items, sid):
    import emoji
    data = emoji.EMOJI_DATA
    r = []
    for it in items:
        cand = [it, it + '️', it.replace('⃣', '️⃣')]
        # ZWJ 序列裡每個需要 FE0F 的部分補上
        if '‍' in it: cand.append('‍'.join(p if p in data and data[p]['status'] == 2 else p + '️' for p in it.split('‍')))
        ok = next((c for c in cand if c in data and data[c]['status'] == 2), None)
        if ok is None: print('  !! not an emoji / not fully-qualified:', sid, repr(it)); continue
        if data[ok]['E'] > MAX_EMOJI_VERSION: print('  -- skip (version %s):' % data[ok]['E'], sid, ok); continue
        r.append(ok)
    return r

os.makedirs(out, exist_ok=True)
sym = [(s, n, dedupe(i.split())) for s, n, i in SYMBOLS]
write('Symbols.ini', ['; LightNib 符號盤 / Symbols',
      '; [ ] 是一個分頁；Name= 是分頁名稱（Name.zh-TW= 等為各語言名稱）；Items= 後面是符號，用空白隔開，可以有多行 Items=。',
      '; [ ] starts a page; Name= is its title (Name.en= etc. per language); Items= lists symbols separated by spaces, on as many Items= lines as you like.',
      '; 兩個字的成對括號（例如 「」）插入時游標會放在中間；有選取文字時會把它括起來。'], sym)
emo = [(s, n, dedupe(check_emoji(i.split(), s))) for s, n, i in EMOJI]
write('Emoji.ini', ['; LightNib 表情盤 / Emoji',
      '; 格式和 Symbols.ini 相同。只收預設（黃色）膚色，人物盡量用不分性別的版本。',
      '; Same format as Symbols.ini. Default (yellow) skin tone only; gender-neutral people where possible.'], emo)
for s, n, i in sym: print('Symbols', s, len(i))
for s, n, i in emo: print('Emoji', s, len(i))
print('symbols total', sum(len(i) for _, _, i in sym), 'emoji total', sum(len(i) for _, _, i in emo))
