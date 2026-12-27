# SGCtoys

여러 프로그램이 하던 일을 하나로 모은 개인용 Windows 도구예요.

## 새 PC에 설치하기

1. [SGCtoys-Setup.exe](https://github.com/sgc0907/SGCtoys/releases/latest/download/SGCtoys-Setup.exe)를 받아요.
2. `SGCtoys-Setup.exe`를 실행하고 **설치**를 눌러요. 관리자 권한은 필요 없어요.
3. Windows가 경고하면 **추가 정보 → 실행**을 눌러요. 서명이 없는 파일이라 그래요.

새 버전이 나오면 한 번 알려 줘요. 대시보드 **일반 → 업데이트**를 누르면 받아서 바꿔요. 자동 확인은 끌 수 있어요.

다른 PC의 설정을 옮기려면 대시보드 **일반 → 설정 옮기기**에서 내보내고 가져와요.

### 따로 해야 하는 것

| 기능 | 할 일 |
|---|---|
| 번역 (LingoDeck) | LingoDeck 페이지에서 모델 받기 (4GB) |
| OTP (OTPVault) | 새로 가져오기. 비밀키는 설정 파일에 들어가지 않아요 |
| VPN (JapanGate) | OpenVPN 설치 |
| 조명 (Lighting) | OpenRGB 설치. MSI 그래픽카드 조명은 설치 파일에 없어요 |
| 더블클릭으로 열기 | Windows 기본 앱 설정에서 SGCtoys ViewDeck, PlayDeck, ZipDeck 고르기 |

## 들어 있는 기능

| 이름 | 하는 일 |
|---|---|
| FindDeck | Alt+Space로 파일, 프로그램, 계산을 한 창에서 찾기. 파일 검색은 대시보드 FindDeck에서 켜기 (관리자 승인 한 번) |
| SizeDeck | 탐색기 창 아래쪽에 폴더 크기, 누르면 큰 것부터 보기 |
| FreeDeck | "사용 중"이라 못 지울 때 잡고 있는 프로그램을 창 아래에 보여 주고, 버튼 하나로 끝낸 뒤 다시 시도 |
| DockBar | 작업 표시줄 대신 쓰는 독. 아이콘에 마우스를 올리면 창 미리보기(휠 버튼으로 연달아 닫기), 시계 옆에 입력 언어(가/A) 표시와 고르기, 시작 버튼 옮기기, 파일을 끌어 휴지통에 버리기, 위아래 빈칸과 안쪽 여백 고르기 |
| DockClock | 독 시계의 크기와 초, 날짜 고르기 |
| GlassLook | 유리판의 투명도, 흐림, 테두리 빛, 굴절, 그림자 고르기 |
| KeyLayer | CapsLock 레이어, Alt+키로 앱 전환 |
| VolumeFlyout | 화면 모서리에 작은 볼륨 표시. 독과 같은 실시간 유리 |
| SongDeck | 재생 중인 곡 표시. 독을 쓰면 도는 CD로 보이고 곡이 바뀌면 커졌다가 돌아감. 그 위에서 휠로 곡 넘기기, 휠 버튼으로 재생·멈춤. 비어 있을 때 휠 버튼을 두 번 누르면 Spotify 재생. 하트 버튼으로 Spotify 좋아요(로그인이나 확장 설치 없이, Spotify만 켜져 있으면 됨). 좌우 길이 조절 |
| SnapClip · PasteDrop | F1 화면 캡처, 탐색기에 붙여넣으면 이미지 파일로 저장 |
| RecDeck | 화면 녹화 (Shift+F1) |
| SyncDeck | Syncthing을 켜 두고 폴더와 기기 상태를 트레이에서 보기 |
| TalkDeck | 카카오톡 아래 광고 가리기 |
| ZipDeck | 압축과 풀기 |
| ViewDeck | 이미지 보기, 90도 돌려 저장 |
| PlayDeck | 동영상 재생, 찍은 지점으로 정확히 이동, 90도 돌려 저장 |
| LingoDeck | Ctrl+C 두 번으로 번역 (PC 안에서 처리). 짧은 글은 그래픽 메모리 없이 바로, 긴 글은 그래픽카드가 비어 있을 때 그래픽카드로 번역 |
| JapanGate | 일본 VPN 연결 |
| OTPVault | 인증 코드 복사 |
| Lighting | 본체 조명 제어 |

앱별 볼륨, 모니터 밝기와 끄기, CPU·메모리·GPU 표시도 있어요.

화면을 새로 만들 때 지킬 디자인 기준은 [docs/design.md](docs/design.md)에 있어요.

## TitlePick: 유튜브 제목 드래그 (Chrome 확장)

유튜브 제목을 드래그하면 글자만 선택되고 클릭하면 그대로 영상이 열려요. 대시보드의 "찾기와 번역 > TitlePick"에 넣는 순서와 복사 버튼이 있어요. 직접 하려면 `chrome://extensions`에서 개발자 모드를 켜고 "압축해제된 확장 프로그램을 로드합니다"로 `chrome/youtube-title` 폴더를 고르면 돼요.

## 직접 빌드하기

- `find\build.cmd`: 파일 색인 도우미 `SGCfind.exe` 만들기. 바꾸면 대시보드에서 다시 켜야 적용돼요.
- `build.cmd`: `SGCtoys.exe` 만들기. Windows에 들어 있는 컴파일러를 써요.
- `tools/make-setup.ps1`: 설치 파일을 `dist` 폴더에 만들기. 릴리즈 전에 `src/AssemblyInfo.cs`의 버전을 태그와 맞춰요. `models` 폴더의 엔진 파일, winget으로 설치한 FFmpeg, Visual Studio의 C++ 런타임이 필요해요.

## 설치 파일에 같이 들어 있는 프로그램

| 프로그램 | 쓰는 곳 | 라이선스 |
|---|---|---|
| [FFmpeg](https://ffmpeg.org) ([gyan.dev](https://www.gyan.dev/ffmpeg/builds/) full 빌드) | RecDeck, PlayDeck, ViewDeck | GPL v3 |
| [mpv](https://github.com/mpv-player/mpv) (libmpv) | PlayDeck | GPL v2 이상 |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) | LingoDeck | MIT |

각 프로그램의 소스 코드는 위 주소에서 받을 수 있어요.
