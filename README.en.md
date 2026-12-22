<p align="right"><a href="./README.md">한국어</a> · <strong>English</strong></p>

<p align="center"><img src="./docs/banner.svg" alt="JjokPin notes on a desktop" width="100%"></p>
<p align="center"><img src="./docs/logo.svg" alt="JjokPin logo" width="180"></p>

<h1 align="center">JjokPin</h1>
<p align="center">Small notes that stay on your Windows desktop.</p>

<p align="center">
  <a href="https://github.com/l4lib/jjokpin/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/l4lib/jjokpin?label=release"></a>
  <a href="https://github.com/l4lib/jjokpin/blob/main/LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/l4lib/jjokpin"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-587da5">
  <img alt="C sharp and WinForms" src="https://img.shields.io/badge/C%23-WinForms-7667a8">
</p>

**JjokPin is a portable sticky-note app for Windows.** Run it without an installer; your notes and settings stay in the application folder.

<p align="center"><a href="https://github.com/l4lib/jjokpin/releases/latest"><strong>Download the latest release</strong></a></p>

> The executable is unsigned, so Windows SmartScreen may display a warning. Download it from the official release and verify its SHA-256 checksum.

## Features

- Keep multiple notes open and remember each note's position and size.
- Choose from six pastel colors, keep notes on top, and set opacity from 40% to 100%.
- Change the font size of each note and choose a font and default size for new notes.
- Use the first line as a bold, prominent title.
- It styles and displays basic Markdown text such as bold, title, list, and checkboxes right where you type.
- Press `Ctrl+Alt+N` to create a note; change the shortcut in Settings.
- Search notes and restore hidden notes from the tray's note list.
- Notes save automatically after you stop typing. Text is stored as Markdown.
- Choose a light or dark theme.
- No account, sync, network connection, or usage tracking.

## Screenshots

<p align="center"><img src="./docs/screen-notes.png" alt="Colored notes and the color picker" width="100%"></p>
<p align="center"><sub>Notes and color choices</sub></p>

<p align="center"><img src="./docs/screen-menu.png" alt="Note menu with color and opacity controls" width="76%"></p>
<p align="center"><sub>Color and opacity in the note menu</sub></p>

<p align="center"><img src="./docs/screen-list.png" alt="Searchable note list with hidden-note restore" width="100%"></p>
<p align="center"><sub>Note list</sub></p>

<p align="center"><img src="./docs/screen-dark.png" alt="Notes in the dark theme" width="76%"></p>
<p align="center"><sub>Dark theme</sub></p>

<p align="center"><img src="./docs/screen-markdown.png" alt="Markdown Note: Title, Bold, Checkbox, List" width="60%"></p>
<p align="center"><sub>Markdown notes</sub></p>

## Get started

1. Download `JjokPin-1.0.0.zip` from the [latest release](https://github.com/l4lib/jjokpin/releases/latest).
2. Extract it to a folder where you can write files.
3. Run `JjokPin.exe`. Do not run it from inside the archive.

**Supported systems:** Windows 10 version 1903 or later, or Windows 11, with .NET Framework 4.8.

## How to use it

| Action | How |
|---|---|
| Create a note | `Ctrl+Alt+N`, the note's `…` menu, or the tray menu |
| Keep on top | Click the `📌` button on a note's top bar |
| Pick a color | Right-click the top bar or use the `…` menu |
| Set opacity and font size | Use the note's `…` menu (`F10` opens it) |
| Change font size | Use the `…` menu or hold `Ctrl` while scrolling the mouse wheel |
| Find or restore a note | Choose `노트 목록…` (Note list) from the tray menu |
| Set the font and default size | Choose `글꼴…` (Font) from the tray menu |
| Hide a note | Click `×`. The note is not deleted. |
| Show notes again | Double-click the tray icon or choose `모두 보이기` (Show all) from the tray menu |
| Switch to the dark theme | Choose `어두운 테마` (Dark theme) from the tray menu |
| Open settings or quit | Right-click the tray icon and choose `설정…` (Settings) or `종료` (Exit) |
| Move or resize a note | Drag its top bar or window edge |
| Delete a note | Choose `삭제` (Delete) in `…`. Its files move to the `trash` folder. |

The app interface and menus are in Korean.

## Markdown

When you write Markdown in a memo, it styles and displays the text immediately as you type. Since the text is saved exactly as it is, the content remains the same even if you open the `.md` file in a different editor. Symbols such as `**` and `#` are not deleted but remain faint.

- The first line always appears as the title of the memo. It is the same even if it starts with `#`.
- `# Title`, `## Title`, `### Title`: Title line (three levels size)
- `**bold**`, `*italic*`, `~~strike~~`
- `` `code` ``: Code inside a line. Wrapping it in three backticks creates a code block.
- `- item`, `1. item`: List. Press `Enter` at the end of a line to insert the next item symbol, and press `Enter` on an empty item to end the list.
- `- [ ] todo`, `- [x] done`: Checkbox. Pressing inside the box swaps `[ ]` and `[x]`, and faintly strikes through completed tasks.
- `> quote`
- Other grammar, such as links, images, and tables, appears as regular text.

## Data and privacy

JjokPin stores notes and settings in `JjokPinData`, next to the executable. Copy the folder with the app to move your notes. Settings are not written to the registry. Enabling run at Windows startup adds one shortcut to the Startup folder.

```text
JjokPinData/
├── settings.json       app settings
├── notes/              note text (.md) and appearance (.json)
└── trash/              deleted notes
```

Note text is stored as unencrypted UTF-8 Markdown files. Do not put passwords or other sensitive information in your notes. Quit JjokPin before editing note files by hand; the app may overwrite your edits the next time it saves.

## FAQ

<details>
<summary>I clicked X and my note disappeared.</summary>

X hides the note. To show it again, double-click the tray icon or choose <strong>모두 보이기</strong> (Show all) from the tray menu. To exit JjokPin, right-click the tray icon and choose <strong>종료</strong> (Exit).
</details>

<details>
<summary>Can I move my notes to another PC or a USB drive?</summary>

Copy the `JjokPinData` folder with `JjokPin.exe`. Make sure the USB drive or destination folder allows writing.
</details>

<details>
<summary>Where are my notes stored?</summary>

They are stored in `JjokPinData` beside the executable. Note text is in `.md` files; colors, position, and other appearance settings are in `.json` files.
</details>

<details>
<summary>How do I remove all notes and settings?</summary>

Quit JjokPin (right-click the tray icon → <strong>종료</strong>, Exit) and delete the `JjokPinData` folder beside the app. Deleted notes are stored in its `trash` folder, so they are removed with it.
</details>

<details>
<summary>How do I remove the app completely?</summary>

If startup is enabled, first turn off <strong>윈도우를 켤 때 쪽핀 실행</strong> (Run JjokPin when Windows starts) in Settings. Then right-click the tray icon, choose <strong>종료</strong> (Exit), and delete the application folder. Your notes and settings are in `JjokPinData` beside the app.
</details>

<details>
<summary>Does JjokPin connect to the internet or track usage?</summary>

No. JjokPin does not connect to the network or collect usage data.
</details>

<details>
<summary>Why did Windows SmartScreen show a warning?</summary>

The executable is unsigned, so Windows SmartScreen may show a warning. Confirm that you downloaded it from the official GitHub release, then select <strong>More info</strong> → <strong>Run anyway</strong>. Smart App Control may block the app when it is enabled on Windows 11.

To check the downloaded zip's SHA-256 checksum in PowerShell:

```powershell
Get-FileHash .\JjokPin-1.0.0.zip
```

Compare the output with the SHA-256 value listed on the release page.
</details>

## Contributing

Report bugs and suggest improvements in [GitHub Issues](https://github.com/l4lib/jjokpin/issues). Pull Requests are welcome.

With .NET SDK 8 or later, build and test from the repository root:

```sh
dotnet test tests/JjokPin.Tests
dotnet build src/JjokPin -c Release
```

## License

JjokPin is distributed under the [MIT License](https://github.com/l4lib/jjokpin/blob/main/LICENSE).
