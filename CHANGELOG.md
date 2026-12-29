# 변경 기록 · Changelog

## [Unreleased]

### 한국어
- 메모에 마크다운을 쓰면 굵게·기울임·취소선·제목·목록·체크 칸·인용·코드를 입력하는 자리에서 바로 보여 줍니다. 저장되는 글자는 그대로입니다.
- 목록 줄 끝에서 `Enter`를 누르면 다음 항목이 이어지고, 체크 칸을 누르면 `[ ]`와 `[x]`가 바뀝니다.
- 메모 잠금: 마스터 암호로 메모를 암호화합니다. 고른 메모만 잠그거나 전체를 잠글 수 있고, 처음에는 꺼져 있습니다. 쓰지 않으면 자동으로 다시 잠급니다.
- 옛 메모장의 한국어 ANSI 형식으로 저장한 메모 파일도 글자가 깨지지 않게 읽습니다. 글자 형식을 알 수 없는 파일은 읽기 전용으로 보여 주고 내용을 바꾸지 않습니다.
- 메모를 저장하는 도중에 종료되면, 다음에 켤 때 저장하지 못한 글을 메모로 되살립니다.
- 어두운 테마에서 스크롤 막대도 어두운 색으로 보입니다.
- 글 꾸미기 단축키: `Ctrl+B` 굵게, `Ctrl+I` 기울임, `Ctrl+Shift+X` 취소선. 다시 누르면 벗깁니다.
- `**`, `#` 같은 마크다운 기호는 커서가 있는 줄에서만 보이고, 노트 목록의 미리보기에서는 보이지 않습니다. 저장한 글, 복사, 검색은 달라지지 않습니다.
- 메모 위쪽 바에 첫 줄이 제목으로 보입니다. 위쪽 바를 두 번 누르거나 메뉴에서 제목을 따로 정할 수 있고, 창 이름과 노트 목록에도 같은 제목이 나옵니다. 메모를 잠그면 제목도 함께 암호화합니다.
- 위쪽 바의 퍼센트가 투명도 대신 글자 크기를 보여 줍니다. 새 메모 기본 크기가 100%입니다. 투명도는 메뉴에 있습니다.
- 메모의 잠금을 없애다 저장에 실패했을 때, 쓰다 만 텍스트 파일을 남기지 않습니다.
- 앱 아이콘을 노란 메모와 빨간 압정으로 바꿨습니다.
- 잠긴 메모의 색이나 글자 크기를 바꾸면 자물쇠 대신 빈 편집창이 나오고, 거기 쓴 글이 저장되지 않던 문제를 고쳤습니다.

### English
- When you enter Markdown syntax, it is displayed on the spot as bold, title, list, checkbox, etc. The saved text remains unchanged.
- Press `Enter` at the end of a list line to continue to the next item, and press the checkbox to swap `[ ]` and `[x]`.
- Memo Lock: Encrypts memos with a master password. You can lock only selected memos or all of them; the default is Off. It automatically locks again if not used.
- It reads memo files saved in the Korean ANSI format of the old Notepad without characters being corrupted. Files with unknown character formats are displayed in read-only mode and their contents are not changed.
- If JjokPin closes while saving a memo, the unsaved text will be restored as a memo the next time you turn it on.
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
