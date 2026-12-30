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
- The first line of the memo is displayed as the title in the bar at the top of the memo. You can set the title yourself if you wish.
- It styles and displays basic Markdown text such as bold, title, list, and checkboxes right where you type. You can also format text using shortcuts `Ctrl+B` and `Ctrl+I`.
- Press `Ctrl+Alt+N` to create a note; change the shortcut in Settings.
- Search notes and restore hidden notes from the tray's note list.
- Notes save automatically after you stop typing. Text is stored as Markdown.
- You can encrypt and lock notes with a master password. Lock only selected notes or lock all (default is off).
- Choose a light or dark theme.
- There is no account, synchronization, or usage history collection. It connects to the internet only when you press `업데이트 확인` (Check for updates) in Settings.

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

1. Download `JjokPin-1.2.0.zip` from the [latest release](https://github.com/l4lib/jjokpin/releases/latest).
2. Extract it to a folder where you can write files.
3. Run `JjokPin.exe`. Do not run it from inside the archive.

**Update from previous version:** Close JjokPin and overwrite only `JjokPin.exe` with a new file. Leave the `JjokPinData` folder containing memos and settings as is.

**Supported systems:** Windows 10 version 1903 or later, or Windows 11, with .NET Framework 4.8.

## How to use it

| Action | How |
|---|---|
| Create a note | `Ctrl+Alt+N`, the note's `…` menu, or the tray menu |
| Keep on top | Click the `📌` button on a note's top bar |
| Pick a color | Right-click the top bar or use the `…` menu |
| Set opacity and font size | Use the note's `…` menu (`F10` opens it) |
| Change font size | Use the `…` menu or hold `Ctrl` while scrolling the mouse wheel |
| Check font size | View the percentage displayed on the top bar of the note. The default size for a new note is 100%. |
| Bold, italics, strikethrough | Select text and press `Ctrl+B`, `Ctrl+I`, `Ctrl+Shift+X`. Pressing again removes the formatting. |
| Change Title | Double-click the top bar of the memo or select `제목 바꾸기…` (Change Title) from the `…` menu. If you leave it blank, the first line becomes the title again. |
| Find or restore a note | Choose `노트 목록…` (Note list) from the tray menu |
| Set the font and default size | Select `설정…` (Settings) from the tray menu, then select `글꼴·모양` (Fonts and styles). |
| Hide a note | Click `×`. The note is not deleted. |
| Show notes again | Double-click the tray icon or choose `모두 보이기` (Show all) from the tray menu |
| Switch to the dark theme | Choose `어두운 테마` (Dark theme) from the tray menu |
| Lock/Unlock a Memo | Select `이 메모 잠그기…` (Lock this memo…) from the memo’s `…` menu. To unlock, click the locked memo and enter the password. |
| Choose a lock method | Select `설정…` (Settings) from the tray menu, then select `잠금` (Lock). |
| Immediately lock open memos | Select `이 메모 다시 잠그기` (Lock this memo again) from the `…` menu of the memo. In Full Lock, the name of this item is `모든 메모 다시 잠그기` (Relock all memos). |
| Open settings or quit | Right-click the tray icon and choose `설정…` (Settings) or `종료` (Exit) |
| Move or resize a note | Drag its top bar or window edge |
| Delete a note | Choose `삭제` (Delete) in `…`. Its files move to the `trash` folder. |

The app interface and menus are in Korean.

## Markdown

When you write Markdown in a memo, it styles and displays the text immediately as you type. Since the text is saved exactly as it is, the content remains the same even if you open the `.md` file in a different editor. Symbols such as `**` and `#` are visible only on the line where the cursor is located and are hidden on other lines. Since they are only hidden and not deleted, the symbols remain in saved `.md` files, copied text, and search results. List symbols and checkboxes are always visible.

- If the first line does not have Markdown, that line is displayed in large, bold format as the title of the note. If the first line has Markdown, it is formatted the same as the other lines.
- Selecting text and pressing `Ctrl+B` (Bold), `Ctrl+I` (Italic), or `Ctrl+Shift+X` (Strikethrough) adds symbols before and after the text, and pressing them again removes the symbols. If no text is selected, a pair of symbols is inserted and the cursor is placed between them. After finishing typing, pressing the shortcut key one more time moves the cursor outside the symbols.
- Symbols such as `#` and `-` do not appear in the titles visible at the top of the memo and in the note list.
- `# Title`, `## Title`, `### Title`: Title line (three levels size)
- `**bold**`, `*italic*`, `~~strike~~`
- `` `code` ``: Code inside a line. Wrapping it in three backticks creates a code block.
- `- item`, `1. item`: List. Press `Enter` at the end of a line to insert the next item symbol, and press `Enter` on an empty item to end the list.
- `- [ ] todo`, `- [x] done`: Checkbox. Pressing inside the box swaps `[ ]` and `[x]`, and faintly strikes through completed tasks.
- `> quote`
- Other grammar, such as links, images, and tables, appears as regular text.

## Memo Lock

Select the lock method in `설정…` (Settings) → `잠금` (Lock). Both methods use a single master password.

- **Disabled** (Default): Saves memos as a regular text file.
- **Lock selected memos only**: Lock memos one by one from the `…` menu. Tapping a locked memo will prompt for a password and unlock only that memo.
- **Full Lock**: All notes are unlocked by entering a password once when starting the JjokPin program. It encrypts all existing notes, notes in `trash`, and newly created notes.

Locked notes display only a lock icon instead of text, and appear as `잠긴 메모` (Locked Memo) in the window name and note list. The user-defined title is also encrypted along with the text. While unlocked, the title is displayed only in the top bar of the memo. If you need a distinguishing name, use `별명…` (alias…) from the `…` menu. **Aliases are not encrypted.**

**If the memo is automatically locked again**

- When not in use for a set amount of time (1, 5, or 15 minutes, default 5 minutes). In the method of locking only selected memos, the time that memo is not used is measured, and in the method of locking the whole, the time that the computer is not used is measured.
- When the user locks Windows, when the computer enters sleep mode, when JjokPin is closed, when locking the memo again from the menu, or when `쪽핀 잠그기` (Lock JjokPin) is pressed.
- In the lock only selected notes method, notes are locked even when you press `×` to hide them. In the lock all method, hidden notes are not locked so that they can be found again in the list.
- If there are posts that failed to save, the memo is not locked to prevent loss. It is locked only when the save is successful.

Text copied from a locked note does not appear in the Windows Clipboard history, is not synced to other devices, and is deleted from the clipboard after 30 seconds. Turning on the optional setting hides unlocked notes from Screen Capture and Screen Sharing (Windows 10 version 2004 or later).

> **If you forget the password, there is no way to retrieve the locked memo.** There are no hints or emergency passwords.

**What this lock cannot prevent**

- Malicious programs, keystroke interception, and programs that read computer memory while unlocked
- Another person viewing the screen or filming the screen with a mobile phone when the memo is unlocked and the user leaves their seat
- Files that were already copied or backed up before locking, and deleted originals that may remain on the disk. This also includes titles chosen directly by the user. For passwords for other services already written in the memo, it is safer to change them to new passwords for those services after locking the memo.
- Guessing short or obvious passwords
- Deleting locked memo files or replacing them with older files. The memo's color, location, nickname, modification time, and approximate length are also visible.

If you manage a lot of passwords, a dedicated app like KeePass is more suitable. JjokPin's memo lock is intended to protect a few notes.

<details>
<summary>Encryption method and file</summary>

- The text is encrypted with AES-256-CBC. Before decryption, the file is verified to be untampered with using HMAC-SHA256. A random key is used for each memo, and that key is wrapped in a key generated from the master password using PBKDF2-SHA256 (600,000 iterations).
- Locked notes are `notes/*.locked` files. Each file contains the information needed to open it, so even if the other files are lost, they can be opened as long as you know the password. You can also move the entire folder to another PC.
- `lock.key` contains the lock method and a value for password verification. If it is lost, it is recreated when a password is entered.
- When locking, unlocking, or changing the password, the original is deleted only after reopening the new file for comparison. If the process is interrupted, it resumes when the password is entered next. If the password change is interrupted, you can enter either the previous or the new password, and all notes will be unified under that entered password.
- If the full lock is interrupted, the remaining memo files remain as plain text until a password is entered to fully lock them. During this time, text in the note list, window name, and memo window is hidden, and it is indicated that the files are not yet encrypted.
- When unlocking a memo, JjokPin reopens the newly written text file to check if it matches the text in the locked file. If the texts are different, JjokPin does not delete the locked file but notifies the user. The same applies even if the locked file contains text but the memo is empty.
- If JjokPin terminates while saving a memo and the text remains only in a temporary file (`.md.tmp`), the text will be restored as a separate memo the next time JjokPin is turned on. In full lock mode, it will be restored as a locked memo when a password is entered. JjokPin does not overwrite files that have the same name as the locked memo but different contents.
- Even if you change the memo lock to disabled, locked memos in `trash` folder remain encrypted. If you return the file to the `notes` folder, you can open it using the password used to lock the memo.
- In JjokPin version 1.0.0, locked memos are not displayed, but the files remain.
</details>

## Data and privacy

JjokPin stores notes and settings in `JjokPinData`, next to the executable. Copy the folder with the app to move your notes. Settings are not written to the registry. Enabling run at Windows startup adds one shortcut to the Startup folder.

```text
JjokPinData/
├── settings.json       app settings
├── lock.key            Lock method and password verification (only when using the lock)
├── notes/              note text (.md) and appearance (.json). The extension for a locked memo is .locked
└── trash/              deleted notes
```

The body of an unlocked memo is UTF-8 Markdown text and is saved as an unencrypted file. To store sensitive content, first create and lock a blank note, and then write the content. If you lock the note after writing the content, unencrypted previous files may remain on the disk. It reads memo files saved in the Korean ANSI format of the old Notepad without characters being corrupted. Files with unknown character formats are displayed in read-only mode and their contents are not changed. Quit JjokPin before editing note files by hand; the app may overwrite your edits the next time it saves.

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

They are stored in `JjokPinData` beside the executable. The memo body is saved in file `.md`. The color, position, and user-defined title are saved in file `.json`.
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

Usage history is not collected. It connects to the network only when you click the <strong>업데이트 확인</strong> (Check for updates) button in Settings, and asks GitHub’s public release address (`api.github.com`) for the newest version once. It does not send notes, the version being used, or PC information. Like other web connections, the connected IP address is visible on GitHub. It does not check automatically, nor does it download or change new versions on its own.
</details>

<details>
<summary>Why did Windows SmartScreen show a warning?</summary>

The executable is unsigned, so Windows SmartScreen may show a warning. Confirm that you downloaded it from the official GitHub release, then select <strong>More info</strong> → <strong>Run anyway</strong>. Smart App Control may block the app when it is enabled on Windows 11.

To check the downloaded zip's SHA-256 checksum in PowerShell:

```powershell
Get-FileHash .\JjokPin-1.2.0.zip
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
