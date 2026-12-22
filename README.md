<p align="right"><a href="./README.en.md">English</a> · <strong>한국어</strong></p>

<p align="center"><img src="./docs/banner.svg" alt="책상 위 쪽핀 메모" width="100%"></p>
<p align="center"><img src="./docs/logo.svg" alt="쪽핀 로고" width="180"></p>

<h1 align="center">쪽핀 · JjokPin</h1>
<p align="center">바탕화면에 붙여 두는 작고 든든한 메모</p>

<p align="center">
  <a href="https://github.com/l4lib/jjokpin/releases/latest"><img alt="최신 릴리스" src="https://img.shields.io/github/v/release/l4lib/jjokpin?label=release"></a>
  <a href="https://github.com/l4lib/jjokpin/blob/main/LICENSE"><img alt="MIT 라이선스" src="https://img.shields.io/github/license/l4lib/jjokpin"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-587da5">
  <img alt="C sharp and WinForms" src="https://img.shields.io/badge/C%23-WinForms-7667a8">
</p>

**쪽핀은 윈도우 바탕화면에 메모를 붙여 두는 포터블 메모 앱입니다.** 설치 과정 없이 실행하고, 메모와 설정은 프로그램 폴더 안에 저장합니다.

<p align="center"><a href="https://github.com/l4lib/jjokpin/releases/latest"><strong>최신 버전 다운로드</strong></a></p>

> 실행 파일은 디지털 서명되어 있지 않아 Windows SmartScreen 경고가 표시될 수 있습니다. 공식 릴리스에서 내려받고 SHA-256 값을 확인해 주세요.

## 주요 기능

- 여러 장의 메모를 열어 두고 각 메모의 위치와 크기를 기억합니다.
- 파스텔 색상 6종, 항상 위에 고정, 투명도 40~100%를 지원합니다.
- 메모마다 글자 크기를 바꾸고, 사용할 글꼴과 새 메모의 기본 글자 크기를 설정할 수 있습니다.
- 제목처럼 강조되는 첫 줄로 내용을 한눈에 구분합니다.
- 굵게·제목·목록·체크 칸 같은 기본 마크다운을 입력하는 자리에서 바로 꾸며 보여 줍니다.
- `Ctrl+Alt+N`으로 새 메모를 열고, 설정에서 단축키를 바꿀 수 있습니다.
- 트레이 메뉴의 노트 목록에서 메모를 검색하고 숨긴 메모를 다시 표시합니다.
- 입력을 멈추면 자동으로 저장합니다. 메모는 Markdown 텍스트로 남습니다.
- 밝은 테마와 어두운 테마를 제공합니다.
- 인터넷 연결, 계정, 동기화, 사용 기록 수집 없이 사용할 수 있습니다.

## 화면

<p align="center"><img src="./docs/screen-notes.png" alt="색이 다른 메모와 색상 선택" width="100%"></p>
<p align="center"><sub>메모와 색상 선택</sub></p>

<p align="center"><img src="./docs/screen-menu.png" alt="메모 메뉴와 색·투명도 설정" width="76%"></p>
<p align="center"><sub>메모 메뉴에서 색과 투명도 선택</sub></p>

<p align="center"><img src="./docs/screen-list.png" alt="검색과 숨긴 메모 복원을 지원하는 노트 목록" width="100%"></p>
<p align="center"><sub>노트 목록</sub></p>

<p align="center"><img src="./docs/screen-dark.png" alt="어두운 테마의 메모" width="76%"></p>
<p align="center"><sub>어두운 테마</sub></p>

<p align="center"><img src="./docs/screen-markdown.png" alt="마크다운 메모: 제목, 굵게, 체크 칸, 목록" width="60%"></p>
<p align="center"><sub>마크다운 메모</sub></p>

## 빠른 시작

1. [최신 릴리스](https://github.com/l4lib/jjokpin/releases/latest)에서 `JjokPin-1.0.0.zip`을 내려받습니다.
2. 압축을 풀어 쓰기 권한이 있는 폴더에 둡니다.
3. `JjokPin.exe`를 실행합니다. 압축 파일 안에서 바로 실행하지 마세요.

**지원 환경:** Windows 10 버전 1903 이상 또는 Windows 11, .NET Framework 4.8.

## 사용법

| 동작 | 방법 |
|---|---|
| 새 메모 | `Ctrl+Alt+N`, 메모의 `…` 메뉴 또는 트레이 메뉴 |
| 항상 위에 고정 | 메모 위쪽 바의 `📌` 버튼 |
| 색 고르기 | 위쪽 바를 오른쪽 클릭하거나 `…` 메뉴 사용 |
| 투명도와 글자 크기 | 메모의 `…` 메뉴 (`F10`으로 메뉴 열기) |
| 글자 크기 바꾸기 | `…` 메뉴 또는 `Ctrl`을 누른 채 마우스 휠 |
| 메모 찾기·복원 | 트레이 메뉴의 `노트 목록…` |
| 글꼴·새 메모 기본 크기 | 트레이 메뉴의 `글꼴…` |
| 메모 숨기기 | 메모의 `×` 버튼. 내용은 삭제되지 않습니다. |
| 메모 다시 표시 | 트레이 아이콘 두 번 클릭 또는 트레이 메뉴의 `모두 보이기` |
| 어두운 테마 전환 | 트레이 메뉴의 `어두운 테마` |
| 설정 열기·앱 종료 | 트레이 아이콘을 오른쪽 클릭한 뒤 `설정…` 또는 `종료` 선택 |
| 메모 옮기기·크기 변경 | 위쪽 바를 끌거나 창 가장자리를 끌기 |
| 메모 삭제 | `…` 메뉴에서 `삭제`. 삭제한 파일은 `trash` 폴더로 이동합니다. |

앱 메뉴와 메모 화면은 한국어로 표시됩니다.

## 마크다운

메모에 마크다운을 쓰면 입력하는 자리에서 바로 꾸며 보여 줍니다. 글자는 그대로 저장되므로 `.md` 파일을 다른 편집기로 열어도 같은 내용입니다. `**`, `#` 같은 기호는 지워지지 않고 흐리게 남습니다.

- 첫 줄은 언제나 메모의 제목으로 보입니다. `# `로 시작해도 같습니다.
- `# Title`, `## Title`, `### Title`: 제목 줄(세 단계 크기)
- `**bold**`, `*italic*`, `~~strike~~`
- `` `code` ``: 줄 안의 코드. 세 개의 역따옴표로 위아래를 감싸면 코드 블록이 됩니다.
- `- item`, `1. item`: 목록. 줄 끝에서 `Enter`를 누르면 다음 항목 기호가 들어가고, 빈 항목에서 `Enter`를 누르면 목록이 끝납니다.
- `- [ ] todo`, `- [x] done`: 체크 칸. 칸 안쪽을 누르면 `[ ]`와 `[x]`가 바뀌고, 한 일은 흐리게 취소선이 그어집니다.
- `> quote`
- 링크, 이미지, 표처럼 그 밖의 문법은 보통 글자로 보입니다.

## 데이터와 개인정보

쪽핀은 프로그램과 같은 폴더의 `JjokPinData`에 메모와 설정을 저장합니다. 폴더째 복사하면 다른 위치로 옮길 수 있습니다. 레지스트리에는 설정을 저장하지 않습니다. Windows 시작 시 자동 실행을 켜면 시작프로그램 바로가기 하나가 추가됩니다.

```text
JjokPinData/
├── settings.json       앱 설정
├── notes/              메모 본문 .md와 표시 설정 .json
└── trash/              삭제한 메모
```

메모 본문은 UTF-8 Markdown 텍스트이며 암호화되지 않은 파일로 저장됩니다. 비밀번호 같은 민감한 정보는 적지 마세요. 쪽핀을 종료한 뒤 메모 파일을 직접 수정해 주세요. 쪽핀이 실행 중이면 이후 저장 시 변경 내용을 덮어쓸 수 있습니다.

## FAQ

<details>
<summary>메모의 X를 눌렀더니 사라졌어요.</summary>

X는 메모를 숨깁니다. 다시 표시하려면 트레이 아이콘을 두 번 클릭하거나 트레이 메뉴에서 <strong>모두 보이기</strong>를 선택하세요. 앱을 종료하려면 트레이 아이콘을 오른쪽 클릭하고 <strong>종료</strong>를 선택하세요.
</details>

<details>
<summary>메모를 다른 PC나 USB로 옮길 수 있나요?</summary>

`JjokPin.exe`와 같은 위치의 `JjokPinData` 폴더를 함께 복사하세요. USB나 이동식 드라이브에서는 저장 권한이 있는지 확인해 주세요.
</details>

<details>
<summary>메모는 어디에 저장되나요?</summary>

프로그램 옆 `JjokPinData` 폴더에 저장됩니다. 메모 본문은 `.md`, 색상과 위치 같은 표시는 `.json` 파일입니다.
</details>

<details>
<summary>메모와 설정을 모두 지우려면 어떻게 하나요?</summary>

쪽핀을 종료하고(트레이 아이콘 오른쪽 클릭 → <strong>종료</strong>) 프로그램 옆의 `JjokPinData` 폴더를 삭제하세요. 삭제한 메모도 이 폴더 안의 `trash`에 있으므로 함께 지워집니다.
</details>

<details>
<summary>앱까지 완전히 지우려면 어떻게 하나요?</summary>

자동 실행을 켰다면 설정에서 <strong>윈도우를 켤 때 쪽핀 실행</strong>을 먼저 끄세요. 그다음 트레이 아이콘을 오른쪽 클릭해 <strong>종료</strong>를 선택하고 프로그램 폴더를 삭제하세요. 메모와 설정은 프로그램 옆 `JjokPinData` 폴더에 있습니다.
</details>

<details>
<summary>쪽핀은 인터넷에 연결하거나 사용 기록을 수집하나요?</summary>

아니요. 쪽핀은 네트워크에 연결하지 않고 사용 기록도 수집하지 않습니다.
</details>

<details>
<summary>SmartScreen 경고가 표시돼요.</summary>

실행 파일에 디지털 서명이 없어 Windows SmartScreen 경고가 표시될 수 있습니다. 공식 GitHub 릴리스에서 받은 파일인지 확인한 뒤, 경고 창에서 <strong>추가 정보</strong> → <strong>실행</strong>을 선택하세요. Windows 11에서 Smart App Control이 켜져 있으면 실행이 차단될 수 있습니다.

내려받은 zip 파일의 SHA-256 값은 PowerShell에서 확인할 수 있습니다.

```powershell
Get-FileHash .\JjokPin-1.0.0.zip
```

출력된 값을 릴리스에 표시된 SHA-256 값과 대조하세요.
</details>

## 기여하기

버그 제보와 개선 제안은 [GitHub Issues](https://github.com/l4lib/jjokpin/issues)에 남겨 주세요. 코드 변경은 Pull Request로 환영합니다.

.NET SDK 8 이상 환경에서 저장소 루트에서 빌드하고 테스트할 수 있습니다.

```sh
dotnet test tests/JjokPin.Tests
dotnet build src/JjokPin -c Release
```

## 라이선스

쪽핀은 [MIT 라이선스](https://github.com/l4lib/jjokpin/blob/main/LICENSE)로 배포합니다.
