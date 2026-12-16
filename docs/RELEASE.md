# 릴리스 작성 규칙

## 버전
- 태그는 `vX.Y.Z`([유의적 버전](https://semver.org/lang/ko/)). 새 기능은 `Y`, 고침·화면 다듬기는 `Z`를 올립니다.
- 사전 공개판은 `vX.Y.Z-rc.1`처럼 쓰고 GitHub에서 pre-release로 표시합니다. `<Version>`에도 같은 값을 적습니다.
- 버전은 `src/JjokPin/JjokPin.csproj`의 `<Version>`과 같아야 합니다.
- 이미 낸 태그와 릴리스는 지우거나 옮기지 않습니다. 고칠 것이 있으면 새 버전을 냅니다. 설명 글은 고쳐도 됩니다.

## 제목과 첨부
- 제목: `쪽핀 X.Y.Z`
- 첨부: `JjokPin-X.Y.Z.zip`, `JjokPin-X.Y.Z.zip.sha256` (`tools/package.sh`가 만듭니다)

## 본문
첫 릴리스는 `업데이트 방법` 대신 `시작 방법`을 쓰고 비교 링크를 넣지 않습니다.

아래 순서를 지키고, 내용이 없는 항목은 뺍니다. 제목에 이모지를 넣지 않습니다.

```markdown
> 주의할 것 한 줄(있을 때만)

## 바뀐 점
### 새로운 기능
### 바뀐 것
### 고친 것
- 항목 (#이슈 번호)

## 업데이트 방법
- 기존 메모·설정이 유지되는지, SmartScreen 안내

## 내려받기 확인
SHA-256 (JjokPin-X.Y.Z.zip): `...`

**Full Changelog**: https://github.com/l4lib/jjokpin/compare/vA.B.C...vX.Y.Z
```

## 순서
1. `<Version>`을 올리고 `CHANGELOG.md`에 같은 내용을 적습니다.
2. `tools/package.sh`를 돌립니다(테스트 → 새 빌드 → `dist/`).
3. 화면이 바뀌었으면 README 그림을 새로 찍어 바꿉니다.
4. `main`에 올리고(강제 푸시 금지) 릴리스를 만듭니다.
5. 첨부를 다시 내려받아 SHA-256이 같은지 확인합니다.
