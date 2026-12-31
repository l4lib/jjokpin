# 변경 기록 · Changelog

## [1.3.0] - 2026-12-31

### 한국어
- 체크 칸(`- [ ]`, `- [x]`)이 글자 대신 진짜 네모와 체크 표시로 보입니다. 네모 어디를 눌러도 바뀌고, 커서가 있는 줄은 `Ctrl+Enter`로도 바뀝니다. 저장한 파일, 복사한 글, 검색 결과에는 글자가 그대로 있습니다.
- 줄 맨 앞에 `[]`나 `[ ]`를 치고 띄어 쓰면 체크 칸이 됩니다. `Ctrl+Z`를 한 번 누르면 친 그대로 돌아갑니다. 붙여넣은 글, 이미 있던 글, 코드 블록 안의 글은 바꾸지 않습니다.
- `Shift`를 누른 채 마우스 휠을 굴리면 메모의 투명도가 10%씩 바뀝니다(40~100%). 바꾼 값은 위쪽 바에 잠깐 보입니다. `Ctrl+Shift+휠`은 `Ctrl+휠`처럼 글자 크기를 바꿉니다.
- 체크 표시를 되돌린 뒤 이어서 치면 체크 칸의 글자가 지워지던 것을 고쳤습니다.

## [1.2.3] - 2026-12-31

### 한국어
- 암호를 바꾸다 꺼진 뒤 그 기록 파일(`lock.next`)이 깨지면, 일부 메모가 열리지 않는데도 까닭을 알리지 않던 것을 고쳤습니다. 기록이 반만 깨졌으면 남은 쪽의 암호로 끝까지 마치고, 그러지 못하면 다른 암호로 잠긴 메모가 몇 개인지 알려 줍니다.
- 암호를 확인하는 1초쯤 사이에 윈도우를 잠그면 전체 잠금과 쪽핀 잠금이 풀린 채 남던 것을 고쳤습니다.
- 다른 프로그램이 메모 파일 하나를 쓰고 있으면 쪽핀이 아예 켜지지 않던 것을 고쳤습니다. 나머지 메모를 열고, 읽지 못한 파일을 알려 줍니다.
- 다른 프로그램이 쓰고 있는 잠긴 메모를 열 때 파일이 깨졌다고 하던 것을 고쳤습니다.
- 메모의 색과 위치를 적은 파일이 중간에 잘렸을 때, 원본을 남기지 않고 덮어쓰던 것을 고쳤습니다.
- 디스크가 꽉 찼을 때 제목만 바꾼 메모를 삭제하면 바꾼 제목이 사라지던 것을 고쳤습니다. 이제 삭제하지 않고 까닭을 알려 줍니다.
- 설정을 저장하지 못했는데도 설정 창이 닫히던 것을 고쳤습니다. 까닭을 알리고 창을 그대로 둡니다.
- 업데이트를 확인할 때 깨진 답이 오면 확인하는 중에서 멈추던 것을 고쳤습니다.
- 화면이 아주 작거나 배율이 클 때 노트 목록의 검색 칸이나 메모 줄이 보이지 않던 것을 고쳤습니다.
- 다른 프로그램을 쓰다가 단축키로 모두 고정을 풀면, 푼 메모가 그 프로그램 앞에 그대로 남던 것을 고쳤습니다. 이제 쓰던 창 뒤로 갑니다.
- 저장한 메모를 다시 열면 한글 제목 아래가 새로 쓸 때보다 넓게 벌어지던 것을 고쳤습니다.

## [1.2.2] - 2026-12-30

### 한국어
- 쪽핀 잠그기를 풀면 마지막에 쓴 메모만 앞에 오고, 고정하지 않은 다른 메모는 열려 있던 프로그램 창 뒤에 남던 것을 고쳤습니다. 이제 모두 앞으로 오고, 메모끼리 겹친 순서도 잠그기 전과 같습니다.

## [1.2.1] - 2026-12-30

### 한국어
- 설정 창 왼쪽 목록에서 지나온 칸이 고른 것처럼 파랗게 남던 것을 고쳤습니다.
- 설정의 잠금 화면에서 설명이 두 줄로 넘어가면 바로 아래 칸에 붙던 것을 고쳤습니다. 다른 설정 화면도 설명이 길어지면 아래 것을 그만큼 내립니다.
- 암호를 정하거나 메모를 풀 때, 안내 글이 길어 줄이 넘어가면 끝부분이 잘리던 것을 고쳤습니다.
- 쪽핀 창에서 글을 쓰다가 `모두 위에 고정`을 누르면 키보드가 다른 메모로 옮겨 가서, 이어서 친 글자가 쓰던 창에 들어가지 않던 것을 고쳤습니다.
- 설정 창을 연 채 모두 고정을 풀면 설정 창이 메모 뒤로 가던 것을 고쳤습니다.
- 설정 창에서 폴더나 브라우저를 열면, 고정한 메모 하나가 고정된 것으로 보이면서 실제로는 풀리던 것을 고쳤습니다.

## [1.2.0] - 2026-12-30

### 한국어
- 노트 목록에서 메모를 오른쪽 클릭하면 메뉴가 열립니다. 제목·별명·색 바꾸기, 잠그기와 풀기, 숨기기와 다시 보이기, 삭제를 목록에서 바로 할 수 있습니다. 메뉴 키나 `Shift+F10`으로도 열리고, `F2`는 제목 바꾸기, `Delete`는 삭제입니다.
- 새 메모 말고도 모두 보이기, 모두 숨기기, 노트 목록, 쪽핀 잠그기에 단축키를 정할 수 있습니다. 필요 없는 단축키는 지울 수 있습니다. 조합이 서로 겹치거나 다른 프로그램이 쓰고 있으면 저장하기 전에 알려 줍니다.
- 모두 위에 고정: 트레이 메뉴나 단축키로 모든 메모를 한 번에 항상 위에 고정하고, 모두 고정돼 있으면 한 번에 풉니다. 숨긴 메모와 잠긴 메모에도 적용되지만 보이게 하거나 잠금을 풀지는 않습니다. 단축키는 처음에 없습니다.
- 쪽핀 잠그기: 트레이 메뉴에서 메모, 노트 목록, 설정 창을 모두 감추고 쪽핀을 통째로 잠급니다. 마스터 암호를 넣어야 다시 보이고, 잠긴 채 끄면 다음에도 잠긴 채 시작합니다. 화면을 가리는 기능이라 암호화하지 않은 메모 파일은 폴더에서 그대로 열립니다. 파일까지 지키려면 `전체 잠그기`를 쓰세요.
- 잠금 설정에 `자동으로 잠글 때 쪽핀도 함께 잠그기`가 생겼습니다. 처음에는 꺼져 있습니다.
- 설정 창을 하나로 모았습니다. 왼쪽에서 일반, 글꼴·모양, 단축키, 잠금, 업데이트, 정보를 고릅니다. 트레이 메뉴의 `글꼴…`은 `설정…` 안으로 옮겼습니다.
- 트레이 아이콘에 마우스를 올리면 버전과 메모 수가 보입니다. 트레이 메뉴는 묶음으로 나누고, 정해 둔 단축키를 오른쪽에 보여 줍니다.
- 업데이트 확인: 설정에서 단추를 누르면 GitHub에 가장 새 버전을 한 번 묻고, 새 버전이 있으면 바뀐 점과 내려받기 페이지를 브라우저로 열 수 있습니다. 단추를 누를 때 말고는 네트워크에 연결하지 않고, 스스로 내려받거나 바꾸지 않습니다.
- 메모 메뉴의 `지금 잠그기`를 `이 메모 다시 잠그기`로 바꿨습니다. 트레이 메뉴의 `지금 잠그기`는 `쪽핀 잠그기`로 바뀌었습니다.
- 저장하지 못해 메모를 다시 잠그지 못하면 까닭을 알려 줍니다.
- 노트 목록이 새로 고쳐질 때 맨 위로 돌아가던 것을 고쳤습니다.
- 항상 위에 고정한 메모가 삭제할지 묻는 상자를 가리던 것을 고쳤습니다.
- 메모를 삭제할지 물을 때 메모 이름을 함께 보여 줍니다. 잠금 메모는 `잠긴 메모`나 별명만 보여 줍니다.
- 화면이 작고 배율이 클 때 노트 목록 맨 아래의 안내 글이 보이지 않던 것을 고쳤습니다.

### English
- Right-clicking a note in the note list opens a menu. You can change the title, nickname, and color, lock or unlock the note, hide or show it again, and delete it. You can also open the menu using the Menu key or `Shift+F10`. Press `F2` to change the title, and press `Delete` to delete the note.
- You can assign shortcuts to Show All, Hide All, Note List, and Lock JjokPin App. You can also delete shortcuts. It notifies you before saving if combinations overlap or if another program is using them.
- Pin All to Top: Use the tray menu or shortcut to pin or unpin all notes to always be on top at once. Hidden notes remain hidden, and locked notes remain locked.
- Lock JjokPin App: Hides all memos, note lists, and settings windows. You must enter the master password to display them again. This feature only obscures the screen. Unencrypted memo files can be opened directly from the folder. To protect the files as well, use `전체 잠그기` (Full Lock).
- New lock setting: Locks the JjokPin app along with the memo when it is automatically locked. The default is Off.
- All settings have been gathered into a single window. Item `글꼴…` (Font) from the tray menu has been moved into `설정…` (Settings).
- Hovering your mouse over the tray icon displays the version and the number of notes. The tray menu shows the pre-set shortcuts.
- Check for updates: Asks GitHub for the latest version only once when you press the button in Settings. JjokPin does not download or install updates automatically.
- Item `지금 잠그기` (Lock now) in the Memo menu has been renamed to `이 메모 다시 잠그기` (Lock this memo again). Item `지금 잠그기` (Lock now) in the Tray menu has been renamed to `쪽핀 잠그기` (Lock JjokPin).
- If you cannot lock the memo again because it was not saved, it will tell you the reason.
- Fixed an issue where the notes list scrolled to the top when refreshed.
- Fixed an issue where the delete confirmation window was hidden behind pinned memos.
- The memo name is displayed in the deletion confirmation window. The title of a locked memo is not displayed.
- Fixed an issue where the guide text at the bottom of the note list was not visible when the screen was small and the display scale was high.

## [1.1.0] - 2026-12-29

### 한국어
- 메모 잠금: 마스터 암호로 메모를 암호화합니다. 고른 메모만 잠그거나 전체를 잠글 수 있고, 처음에는 꺼져 있습니다. 쓰지 않으면 자동으로 다시 잠급니다.
- 메모에 마크다운을 쓰면 굵게·기울임·취소선·제목·목록·체크 칸·인용·코드를 입력하는 자리에서 바로 보여 줍니다. 저장되는 글자는 그대로입니다.
- `**`, `#` 같은 마크다운 기호는 커서가 있는 줄에서만 보이고, 노트 목록의 미리보기에서는 보이지 않습니다. 저장한 글, 복사, 검색은 달라지지 않습니다.
- 목록 줄 끝에서 `Enter`를 누르면 다음 항목이 이어지고, 체크 칸을 누르면 `[ ]`와 `[x]`가 바뀝니다.
- 글 꾸미기 단축키: `Ctrl+B` 굵게, `Ctrl+I` 기울임, `Ctrl+Shift+X` 취소선. 다시 누르면 벗깁니다.
- 메모 위쪽 바에 첫 줄이 제목으로 보입니다. 위쪽 바를 두 번 누르거나 메뉴에서 제목을 따로 정할 수 있고, 창 이름과 노트 목록에도 같은 제목이 나옵니다. 메모를 잠그면 제목도 함께 암호화합니다.
- 위쪽 바의 퍼센트가 투명도 대신 글자 크기를 보여 줍니다. 새 메모 기본 크기가 100%입니다. 투명도는 메뉴에 있습니다.
- 앱 아이콘을 노란 메모와 빨간 압정으로 바꿨습니다.
- 옛 메모장의 한국어 ANSI 형식으로 저장한 메모 파일도 글자가 깨지지 않게 읽습니다. 글자 형식을 알 수 없는 파일은 읽기 전용으로 보여 주고 내용을 바꾸지 않습니다.
- 메모를 저장하는 도중에 종료되면, 다음에 켤 때 저장하지 못한 글을 메모로 되살립니다.
- 디스크가 꽉 찼을 때도 이미 저장된 메모를 지울 수 있습니다.
- 어두운 테마에서 스크롤 막대도 어두운 색으로 보입니다.

### English
- Memo Lock: Encrypts memos with a master password. You can lock only selected memos or all of them; the default is Off. It automatically locks again if not used.
- When you enter Markdown syntax, it is displayed on the spot as bold, title, list, checkbox, etc. The saved text remains unchanged.
- Markdown symbols such as `**` and `#` are visible only on the line where the cursor is located and are not visible in the note list preview. Saved text, copy, and search remain unchanged.
- Press `Enter` at the end of a list line to continue to the next item, and press the checkbox to swap `[ ]` and `[x]`.
- Text formatting shortcuts: Bold `Ctrl+B`, Italic `Ctrl+I`, Strikethrough `Ctrl+Shift+X`. Pressing the same shortcut again removes the formatting.
- The first line of a note is now displayed as the title on the top bar of the note window. Users can set a custom title by double-clicking the top bar or using the menu, and the same title is displayed in the window name and note list. When a note is locked, the title is also encrypted.
- The percentage on the top bar now indicates font size, not transparency. The default size for new notes is 100%. Transparency can be changed in the menu.
- The app icon has changed to a yellow memo and a red thumbtack.
- It reads memo files saved in the Korean ANSI format of the old Notepad without characters being corrupted. Files with unknown character formats are displayed in read-only mode and their contents are not changed.
- If JjokPin closes while saving a memo, the unsaved text will be restored as a memo the next time you turn it on.
- You can delete already saved memos even when the disk is full.
- In the dark theme, the scroll bar is also displayed in a dark color.

## [1.0.0] - 2026-12-16

### 한국어
- 여러 장의 메모를 만들고 색상·고정·투명도·글자 크기를 조절하며 자동 저장할 수 있습니다.
- 노트 목록에서 메모를 검색하고 숨긴 메모를 복원할 수 있습니다.
- 글꼴과 새 메모의 기본 글자 크기를 설정하고 어두운 테마를 사용할 수 있습니다.
- `Ctrl+Alt+N` 단축키와 프로그램 폴더에 저장하는 포터블 방식을 제공합니다.

### English
- Create multiple notes with color, pinning, opacity, and font-size controls, with automatic saving.
- Search notes and restore hidden notes from the note list.
- Choose a font and default size for new notes, and use the dark theme.
- Includes the `Ctrl+Alt+N` shortcut and portable storage beside the app.
