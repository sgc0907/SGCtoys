# Windhawk 모드 분석: SGCtoys로 옮길 수 있을까


## 2026-12-24 저녁: 대체한 것

모드를 그대로 옮기지 않고 같은 일을 하는 기능을 SGCtoys에 새로 만들었어요. 아래 표가 예전 판단보다 우선해요.

| Windhawk 모드 | SGCtoys |
|---|---|
| taskbar-clock-customization, taskbar-dock-animation, taskbar-icon-size, taskbar-notification-icon-spacing, taskbar-start-button-position, taskbar-tray-system-icon-tweaks, windows-11-taskbar-styler | DockBar. 원래 작업 표시줄을 숨기고 독과 시계를 띄움 |
| notifications-placement | NoticeSpot |
| slick-window-arrangement | SnapGlide. 두 가지를 함께 켜지 않음 |
| explorer-details-better-file-sizes | SizeDeck. 탐색기 "크기" 열은 못 채우고, 창 아래쪽에 크기와 큰 순서 목록을 띄움 |
| windows-11-notification-center-styler | 대체 못 함. 알림 센터 안의 모양을 바꾸는 일 |

대체한 모드 9개는 18:32에 껐고 18:45에 Windhawk에서도 지웠어요. 남은 모드 2개(탐색기 폴더 크기, 알림 센터 모양)는 SizeDeck을 써 본 뒤에 정해요. Windhawk를 지우면 알림 센터는 Windows 기본 모양으로 돌아가요.

DockBar에 아직 없는 것: 작업 표시줄 단추의 진행률과 숫자 배지, 두 번째 모니터의 독.

## 다시 확인 (2026-12-24): 완전 대체가 될까

처음 있던 14개 가운데 볼륨 휠과 가운데 클릭 닫기는 이미 SGCtoys로 옮겼고, 지금 켜진 모드는 11개다.

| 묶음 | 모드 | Windhawk 없이 되나 | 근거 |
|---|---|---|---|
| 밖에서 가능 | notifications-placement | **된다** | Windows Sandbox에서 보통 권한 프로그램으로 알림 창("새 알림")을 오른쪽 위로 옮겼고 0.5초 뒤에도 그대로였다. 아래 표의 "어려움"은 틀린 판단이었다. 옮기기 전 자리가 잠깐 보이는지, 여러 알림이 쌓일 때는 아직 보지 않음 |
| 밖에서 가능 | slick-window-arrangement | 자석 붙기는 될 것으로 봄, 미끄러짐은 시험 전 | 창 위치를 밖에서 바꾸는 일. 직접 해 보지는 않음 |
| 작업 표시줄을 새로 만들면 | taskbar-clock-customization, taskbar-dock-animation, taskbar-icon-size, taskbar-notification-icon-spacing, taskbar-start-button-position, taskbar-tray-system-icon-tweaks, windows-11-taskbar-styler | 하나씩은 안 되고 **7개를 한꺼번에** 대체 | 우리가 그리는 막대라 높이·시계·간격은 마음대로. C#으로 만든 RetroBar가 실제 예. 다른 앱의 트레이 아이콘 받기, 창 목록·미리 보기·점프 목록, 원래 작업 표시줄 숨기기를 모두 새로 만들어야 하고, RetroBar도 최근 Windows 업데이트로 숨기기에 문제가 생겼다고 안내한다 |
| 안 됨 | explorer-details-better-file-sizes, windows-11-notification-center-styler | 탐색기와 알림 센터 안쪽을 바꾸는 일 | 비슷한 창을 따로 만들 수는 있어도 원래 화면은 못 바꾼다 |

- 그래서 **완전 대체는 안 된다.** 폴더 크기 열과 알림 센터 테마를 포기하고 작업 표시줄까지 새로 만들면 Windhawk를 지울 수 있다.
- Windhawk는 프로세스마다 2MB쯤이라 지워도 메모리는 거의 늘지 않는다. 다만 Windows 업데이트가 모드를 깨뜨리는 일이 있다(2026년 11월 KB5132061).
- 추천 순서: 알림 위치 → 자석 붙기를 옮기고, 작업 표시줄은 모양을 먼저 정한 뒤 따로 결정.

아래는 12월 19일에 쓴 처음 분석.

조사일 2026-12-19. 설치된 모드 14개 (13개 켜짐, `windows-11-taskbar-styler`는 꺼짐).

## 먼저 알아둘 점

Windhawk 모드는 대상 프로그램(대부분 `explorer.exe`) **안에 DLL로 들어가서** 내부 함수를 바꿔치기합니다.
작업 표시줄 높이, 시계 글자, 아이콘 간격처럼 **작업 표시줄이 그리는 모습 자체**를 바꾸는 일은
밖에서 도는 별도 프로그램(SGCtoys)으로는 할 수 없습니다.
SGCtoys가 같은 일을 하려면 Windhawk 엔진을 새로 만드는 셈이고, C#에는 맞지 않으며
explorer가 불안정해질 위험도 큽니다.

반대로 **입력(마우스·키보드)을 받아서 무언가를 하는 모드**는 SGCtoys가 이미 가진
저수준 훅으로 밖에서도 똑같이 만들 수 있습니다.

## 모드별 판단

| 모드 | 하는 일 (현재 설정) | SGCtoys로? | 이유 |
|---|---|---|---|
| taskbar-volume-control | 작업 표시줄 위에서 휠로 음량 2%씩, 가운데 클릭 음소거 | **옮길 수 있음 (추천)** | 마우스 훅 + 커서가 작업 표시줄 위인지 확인 + Core Audio. 볼륨 표시 모듈과 바로 연결됨 |
| taskbar-button-click | 작업 표시줄 아이콘 가운데 클릭으로 프로그램 닫기(여러 창이면 모두), Ctrl+가운데 클릭은 강제 종료 | 옮길 수 있음 (중간 난이도) | 마우스 훅 + UI Automation으로 커서 아래 작업 표시줄 버튼과 그 창들을 찾아 WM_CLOSE. 버튼↔창 연결이 가끔 부정확할 수 있음 |
| slick-window-arrangement | 창 끌 때 가장자리 자석 붙기(25px, Alt로 끄기), 놓을 때 미끄러지는 애니메이션 | 일부만 | 붙기는 WinEvent(이동 시작/끝)와 창 위치 조정으로 가능. 미끄러짐 애니메이션은 밖에서 하면 끊겨 보임 |
| notifications-placement | 알림을 1번 모니터 오른쪽 위로 | 어려움 | 알림 창이 ShellExperienceHost 내부. 밖에서 옮기면 Windows가 다시 제자리로 되돌림 |
| explorer-details-better-file-sizes | 탐색기 자세히 보기에 폴더 크기, MB/GB 표시 | 불가 | 탐색기 열 표시 코드 자체를 바꿔야 함 |
| taskbar-auto-hide-speed | 자동 숨김 애니메이션 속도 250%, 90fps | 불가 | explorer 내부 애니메이션 |
| taskbar-clock-customization | 시계 형식(초 표시, 요일 줄, 글자 크기), 툴팁에 뉴스 | 불가 | 작업 표시줄 시계를 직접 그림 (따로 띄우는 시계 창이라면 가능하지만 같은 것은 아님) |
| taskbar-dock-animation | 아이콘 마우스 올리면 macOS처럼 커짐 | 불가 | 작업 표시줄 XAML 내부 |
| taskbar-icon-size | 작업 표시줄 높이 70, 아이콘 50 | 불가 | explorer 내부 |
| taskbar-notification-icon-spacing | 트레이 아이콘 간격 20, 넘침 영역 7열 | 불가 | explorer 내부 |
| taskbar-start-button-position | 시작 버튼 항상 왼쪽 | 불가 | explorer/시작 메뉴 내부 |
| taskbar-tray-system-icon-tweaks | 볼륨·배터리·마이크·위치·언어·알림 아이콘 숨김 | 불가 | explorer 내부 |
| windows-11-notification-center-styler | 알림 센터 테마 "Matter" | 불가 | XAML 스타일 주입 |
| windows-11-taskbar-styler (꺼짐) | 독 모양 작업 표시줄 테마 | 불가 | XAML 스타일 주입 |

## 결론과 제안

- **옮길 것**: `taskbar-volume-control` → SGCtoys 볼륨 모듈에 "작업 표시줄 휠로 음량 조절" 추가.
  그러면 볼륨 표시까지 한 프로그램에서 처리되고 Windhawk와 설정이 엇갈릴 일이 없어집니다.
- **옮겨도 되는 것**: `taskbar-button-click`(가운데 클릭 닫기). 원하면 다음 후보.
- **Windhawk에 남길 것**: 나머지 11개. 작업 표시줄·탐색기의 모습을 바꾸는 모드라 별도 프로그램으로는 대체할 수 없습니다.
  Windhawk는 계속 함께 쓰는 것이 맞습니다.
- 옮긴 모드는 Windhawk에서 꺼야 중복 동작하지 않습니다.
