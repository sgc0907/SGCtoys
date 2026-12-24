# SGCtoys 디자인 기준

새 창을 만들거나 화면을 고칠 때 이 문서를 따라요. 값은 모두 `src/Design.cs`에 있으니 창마다 색이나 글꼴을 따로 적지 않아요. 만드는 순서와 판단하는 법은 [design-guide.md](design-guide.md)에 있어요.

## 원칙

1. **화면마다 주인공은 하나예요.** 가장 중요한 것을 왼쪽 위에 두고, 나머지는 크기와 색을 낮춰요.
2. **구분은 여백으로 해요.** 관련 있는 줄은 카드 하나에 모아요. 줄마다 카드를 만들지 않아요.
3. **강조색은 두 곳에만 써요.** 지금 고른 것, 그리고 가장 중요한 동작이에요. 장식으로 쓰지 않아요.
4. **유리는 잠깐 떠 있는 조작 창에만 써요.** 검색 창, 앱별 볼륨, 밝기, 동기화 상태, 자원 표시, 독이 여기에 들어가요. 읽는 내용과 설정 화면은 불투명하게 둬요. 볼륨 표시는 휠을 돌리는 즉시 떠야 해서 화면을 찍는 유리를 쓰지 않아요.
5. **나타나고 사라지는 것은 이어져 보여요.** 창은 살짝 작은 상태에서 커지며 뜨고, 닫으면 그 자리로 줄어들어요. 입력은 첫 장면부터 받아요. 화살표 이동과 볼륨 표시는 기다릴 이유가 없어서 바로 바뀌어요.
6. **Windows 설정을 따라요.** 밝은 테마와 어두운 테마, 강조색, 투명 효과, 애니메이션 효과를 그대로 받아요.

## 값

| 항목 | 값 |
|---|---|
| 글꼴 | Noto Sans KR. 제목은 Medium. 없으면 Segoe UI Variable |
| 글자 크기 | 제목 20, 소제목 11, 본문 10, 설명 9 (pt) |
| 여백 | 4, 8, 12, 16, 24, 32 |
| 둥글기 | 버튼 6, 카드 10, 떠 있는 창 8 (Windows 기본값) |
| 버튼 높이 | 32 |
| 본문 대비 | 4.5:1 이상 |

## 만졌을 때

- 누르는 순간 눌린 모양이 되고, 실행은 뗄 때 해요. 누른 채 벗어나면 취소돼요.
- 움직임은 넘치지 않는 스프링이에요. 독 아이콘을 누르거나 앱을 켤 때만 몰캉하게 넘쳐요(`Spring.Bounce`). 도중에 다시 눌러도 지금 위치에서 이어져요.
- 창이 뜨는 스프링은 0.30, 닫힘은 0.17이에요. 닫히는 동안에도 다음 조작을 막지 않아요.
- 누름은 0.10초, 돌아오기는 0.24초쯤이에요. 0.3초를 넘기지 않아요.
- 움직이는 동안에만 다시 그려요. 멈추면 CPU를 쓰지 않아요.
- Windows에서 애니메이션 효과를 끄면 바로 끝 상태로 바뀌어요.

## 상태

데이터가 나오는 화면은 비었을 때, 읽는 중일 때, 실패했을 때를 모두 만들어요. 실패하면 무엇이 안 됐는지와 다음에 할 일을 적어요. 긴 파일 이름은 …로 줄여요.

## 글

- 해요체로 짧게 써요. 기능이 하는 일을 적고, 자랑하는 말은 빼요.
- 상태를 색으로만 알리지 않아요. 글자나 모양을 같이 써요.

## 만드는 법

| 필요한 것 | 쓰는 것 |
|---|---|
| 색 | `Ui.Window` `Ui.Card` `Ui.Text` `Ui.SubText` `Ui.Border` `Ui.Accent` |
| 글꼴 | `Ui.F(10)`, 굵게는 `Ui.F(11, true)` |
| 버튼 | `new PushButton { Text = "저장", Primary = true }` |
| 켬/끔 | `ToggleSwitch` |
| 우클릭 메뉴 | `new SoftMenu()` |
| 창 테마 | 생성자 끝에서 `Ui.Dress(this)` |
| 떠 있는 창 배경 | `Backdrop`. 뒤 화면이 테마와 반대로 밝거나 어두우면 글자가 읽히게 밝기를 묶어요 |
| 직접 그리는 버튼 줄 | `Pressing` |
| 창이 뜨고 닫히는 움직임 | `Ghost.Rise(this, 10 * s)`를 `Show()` 바로 앞에 |
| 움직임 | `Spring`과 `Motion` |

## 마치기 전에

1. 밝은 테마와 어두운 테마를 모두 그려서 눈으로 봤나요?
2. 눈을 가늘게 떴을 때 가장 먼저 보이는 것이 그 화면의 목적인가요?
3. 빈 화면, 읽는 중, 실패, 긴 이름을 확인했나요?
4. Tab, Enter, Space, Esc로 쓸 수 있나요?
5. 가만히 둘 때 CPU가 0인가요?

## 참고한 자료

- [Apple HIG: Layout](https://developer.apple.com/design/human-interface-guidelines/layout): 배치, 정렬, 묶기, 유리 재질을 쓰는 자리
- [emilkowalski/skills](https://github.com/emilkowalski/skills): 스프링, 누름 반응, 키보드 동작에는 움직임 없음
- [Dionisselami/thinkui](https://github.com/Dionisselami/thinkui): 주인공 하나, 여백 단위, 상태 설계
- [LeoStehlik/no-slop-ui](https://github.com/LeoStehlik/no-slop-ui): 설정 화면의 절제, 색 우선순위
- [prathameshagrawal/design-anti-slop](https://github.com/prathameshagrawal/design-anti-slop): 겉모습보다 내용과 구조를 먼저 고치는 순서

처음 받은 목록 가운데 taste-skill과 hallmark는 웹페이지용이라 뺐어요. animatix는 웹용 코드와 API 키가 필요해서 쓰지 않아요. impeccable, ui-ux-pro-max, anthropics/skills는 이 기준에 따로 가져온 내용이 없어요.
