<p align="center">
  <img src="icon/lightnib-128.png" width="96" alt="LightNib icon">
</p>

<h1 align="center">LightNib 輕筆</h1>

<p align="center">
  A lightweight, portable plain-text editor for Windows.<br>
  輕巧、免安裝的 Windows 純文字編輯器。
</p>

<p align="center">
  <a href="https://github.com/jiesi99/lightNib/releases/latest"><b>⬇ Download the latest release / 下載最新版</b></a><br>
  <sub><a href="#code-signing-policy">Code signing policy</a> · <a href="#privacy-policy">Privacy policy</a></sub>
</p>

<p align="center">
  <a href="https://ko-fi.com/lightnib"><img src="https://img.shields.io/badge/Ko--fi-Support%20LightNib-FF5E5B?logo=ko-fi&logoColor=white" alt="Support LightNib on Ko-fi"></a>
</p>

<!-- Screenshot: add screenshots/main.png, then uncomment the line below. -->
<!-- <p align="center"><img src="screenshots/main.png" width="800" alt="LightNib screenshot"></p> -->

---

## Why LightNib

- **Portable** — unzip and run. Settings and session live next to the exe, so the whole folder can travel on a USB stick.
- **Light** — idle CPU 0%, under 30 MB of memory with several files open (measured on early versions).
- **Offline** — no network access, no update checks, no telemetry.
- **Made for notes** — Ctrl+N creates a dated file (`2026-12-09-01.txt`) in your notes folder right away; empty new files are deleted when closed.

## Features

**Files**
- Multiple files with a sidebar: Open / Folder tree / Recent / Bookmarks (drag to reorder)
- Ctrl+Tab switches between the last two files; session (open files and caret positions) is restored on restart
- Single instance: files opened from Explorer go to the running window
- Encoding auto-detection (UTF-8 with/without BOM, UTF-16, Big5); original encoding and line endings are kept on save
- Safe save (write to a temp file, then replace); asks before closing unsaved files
- Detects changes made by other programs and offers to reload
- Unsaved-change backup to a `backup` folder, with 30-day history

**Editing**
- Line numbers, current-line highlight, word wrap (Alt+Z)
- Find / replace bar (Ctrl+F / Ctrl+H) with match count and case toggle
- VS Code–style shortcuts: duplicate line (Shift+Alt+↑/↓), move line (Alt+↑/↓), multi-cursor (Alt+click/drag), highlight matches while holding Ctrl
- Auto-indent and customizable auto-pairing (`()` `[]` `「」` `《》` …), works with IME input
- CJK-aware double-click word selection with configurable stop characters

**Look & language**
- 6 built-in themes (Dark, Light, Midnight, Forest Whisper, Ocean Breeze, Sweet Pink); themes are simple `.ini` files you can edit
- 7 UI languages: 正體中文, 简体中文, English, 日本語, 한국어, Deutsch, Français
- Helpers: Symbol Box (Alt+1), Emoji Box (Alt+2) and your own Phrase Box (Alt+3) — small floating windows that insert at the cursor without stealing focus; contents are editable `.ini` files in the `Helpers` folder
- Font, size, line spacing and text color in Preferences (Ctrl+,), with live preview

## Requirements

Windows 10 / 11, 64-bit. Uses .NET Framework 4.8, which is built into Windows — nothing else to install.

## Build from source

You need **.NET SDK 8+** or **Visual Studio 2022** (with ".NET desktop development").

```
git clone https://github.com/jiesi99/lightNib.git
cd lightNib
dotnet build -c Release
```

The program is in `bin\Release\`. The first build downloads [Scintilla5.NET](https://github.com/VPKSoft/Scintilla.NET) from NuGet. See [編譯說明.md](編譯說明.md) for details (packaging, folder layout).

## Project layout

| Path | Contents |
| --- | --- |
| `src/` | C# source (WinForms) |
| `themes/` | Built-in themes, embedded into the exe |
| `lang/` | Built-in UI languages, embedded into the exe |
| `lang-src/` | Translation table `strings.txt` and generator `gen_lang.py` |
| `helpers/` | Built-in Symbols / Emoji helper files, embedded into the exe |
| `helpers-src/` | Generator `gen_helpers.py` for the helper files |
| `icon/` | App icon sources |
| `tools/LightNibTheme/` | Theme editor tool |

## Support

LightNib is free and always will be: no ads, no paid edition, no nag screens. If it's useful to you, you can buy me a coffee on **[Ko-fi](https://ko-fi.com/lightnib)**. It helps me keep improving it. Inside the app, the button is in **Settings → About LightNib** and at the bottom of **Settings → User guide** (F1).

<a href="https://ko-fi.com/lightnib"><img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="Support me on Ko-fi"></a>

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Team roles:

- Committers and reviewers: [jiesi99](https://github.com/jiesi99)
- Approvers: [jiesi99](https://github.com/jiesi99)

LightNib is maintained by a single person. Only release builds made from the source code in this repository are signed, and every signing request is approved by the maintainer. Contributions from anyone else (pull requests) are reviewed by the maintainer before they are merged.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

In detail:

- LightNib makes no network connections: no update checks, no telemetry, no crash reports, no accounts.
- Settings, session, backups and your notes are stored only in the program folder (or the folders you choose) on your own computer.
- The **GitHub** and **Ko-fi** buttons in *About LightNib* and the user guide only open the link in your default web browser when you click them. What happens on those websites is covered by the privacy policies of [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement) and [Ko-fi](https://more.ko-fi.com/privacy).
- The bundled editor component [Scintilla5.NET](https://github.com/VPKSoft/Scintilla.NET) does not access the network.

## License

[GPL-3.0](LICENSE). The editor component Scintilla5.NET is MIT-licensed.

Changelog: [CHANGELOG.md](CHANGELOG.md)

---

## 中文說明

**LightNib 輕筆**是一個輕巧、免安裝的 Windows 純文字編輯器。

- **免安裝、可攜帶**：解壓縮後直接執行 `LightNib.exe`；設定檔和工作階段都存在 exe 旁邊，整個資料夾可以帶著走。
- **輕巧**：待機 CPU 0%，開多個檔案記憶體不到 30 MB（早期版本實測）。
- **不連網**：不檢查更新、不回傳任何資料。
- **適合隨手記**：Ctrl+N 直接在筆記資料夾建立 `年-月-日-流水號.txt`；沒寫內容就關掉會自動刪除。

**主要功能**
- 多檔與側邊欄（已開啟／資料夾／最近／書籤，可拖曳排序）、Ctrl+Tab 兩檔切換、重新啟動還原
- 編碼自動辨識（UTF-8、UTF-16、Big5），存檔保留原編碼與換行；安全存檔、外部修改偵測、未存檔內容自動備份
- 搜尋／取代列、仿 VS Code 的複製行／移動行／多游標、自動縮排、自動成對字元（支援注音輸入）
- 中文雙擊選詞（遇空白、標點、括號、引號就停，可自訂）
- 6 個內建主題、7 種介面語言
- 小幫手：符號盒、Emoji 盒、詞語盒（Alt+1／2／3），浮動小視窗點一下就插入到游標位置，不搶焦點；內容是 Helpers 資料夾裡可編輯的 .ini 檔

**下載**：到 [Releases](https://github.com/jiesi99/lightNib/releases/latest) 下載 zip，解壓縮後執行。需要 Windows 10 / 11 64 位元。

**自己編譯**：安裝 .NET SDK 8 以上或 Visual Studio 2022，在原始碼資料夾執行 `dotnet build -c Release`，程式在 `bin\Release\`。詳見 [編譯說明.md](編譯說明.md)。

**贊助**：LightNib 永遠免費，沒有廣告、沒有付費版、不會跳出提醒。如果覺得好用，歡迎到 **[Ko-fi](https://ko-fi.com/lightnib)** 請我喝杯咖啡，支持後續開發。程式裡的贊助按鈕在「設置 → 關於 LightNib」和「設置 → 使用說明」（F1）視窗左下角。

**程式碼簽章**：Windows 版執行檔由 [SignPath.io](https://about.signpath.io) 提供免費程式碼簽章，憑證由 [SignPath Foundation](https://signpath.org) 核發。維護者（提交、審查、核准簽章）目前只有 [jiesi99](https://github.com/jiesi99) 一人，詳見上方 [Code signing policy](#code-signing-policy)。

**隱私權**：LightNib 不會傳送任何資料到其他網路系統，除非使用者自己要求。程式本身完全不連網；「關於」和使用說明裡的 GitHub、Ko-fi 按鈕只是在你點下去時用預設瀏覽器開啟網頁。設定、工作階段、備份和筆記都只存在你自己的電腦上。

**授權**：[GPL-3.0](LICENSE)。每版修改紀錄見 [CHANGELOG.md](CHANGELOG.md)。
