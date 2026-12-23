# 변경 기록 · Changelog

## [Unreleased]

### 한국어
- 메모에 마크다운을 쓰면 굵게·기울임·취소선·제목·목록·체크 칸·인용·코드를 입력하는 자리에서 바로 보여 줍니다. 저장되는 글자는 그대로입니다.
- 목록 줄 끝에서 `Enter`를 누르면 다음 항목이 이어지고, 체크 칸을 누르면 `[ ]`와 `[x]`가 바뀝니다.
- 메모 잠금: 마스터 암호로 메모를 암호화합니다. 고른 메모만 잠그거나 전체를 잠글 수 있고, 처음에는 꺼져 있습니다. 쓰지 않으면 자동으로 다시 잠급니다.
- 옛 메모장의 한국어 ANSI 형식으로 저장한 메모 파일도 글자가 깨지지 않게 읽습니다. 글자 형식을 알 수 없는 파일은 읽기 전용으로 보여 주고 내용을 바꾸지 않습니다.
- 메모를 저장하는 도중에 종료되면, 다음에 켤 때 저장하지 못한 글을 메모로 되살립니다.
- 어두운 테마에서 스크롤 막대도 어두운 색으로 보입니다.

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
