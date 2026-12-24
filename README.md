# SGCtoys

여러 프로그램이 하던 일을 하나로 모은 개인용 Windows 도구예요.

## 새 PC에 설치하기

1. 아래 두 파일을 **같은 폴더**에 받아요.
   - [SGCtoys-Setup.exe](https://github.com/sgc0907/SGCtoys/releases/latest/download/SGCtoys-Setup.exe)
   - [SGCtoys-settings.json](https://github.com/sgc0907/SGCtoys/releases/latest/download/SGCtoys-settings.json) (내 설정)
2. `SGCtoys-Setup.exe`를 실행하고 **설치**를 눌러요. 관리자 권한은 필요 없어요.
3. Windows가 경고하면 **추가 정보 → 실행**을 눌러요. 서명이 없는 파일이라 그래요.

설정 파일은 이름이 `SGCtoys-settings.json` 그대로여야 하고, SGCtoys를 처음 설치하는 PC에서만 자동으로 적용돼요. 이미 쓰던 PC라면 대시보드 **일반 → 설정 가져오기**로 넣어요.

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
| DockBar | 작업 표시줄 대신 쓰는 독. 시작 버튼 옮기기, 파일을 끌어 휴지통에 버리기, 위아래 빈칸과 안쪽 여백 고르기 |
| DockClock | 독 시계의 크기와 초, 날짜 고르기 |
| GlassLook | 유리판의 투명도, 흐림, 테두리 빛, 굴절, 그림자 고르기 |
| KeyLayer | CapsLock 레이어, Alt+키로 앱 전환 |
| VolumeFlyout | 화면 모서리에 작은 볼륨 표시 |
| SongDeck | 재생 중인 곡 표시. 독을 쓰면 도는 CD로 보이고 곡이 바뀌면 커졌다가 돌아감 |
| SnapClip · PasteDrop | F1 화면 캡처, 탐색기에 붙여넣으면 이미지 파일로 저장 |
| RecDeck | 화면 녹화 (Shift+F1) |
| SyncDeck | Syncthing을 켜 두고 폴더와 기기 상태를 트레이에서 보기 |
| TalkDeck | 카카오톡 아래 광고 가리기 |
| ZipDeck | 압축과 풀기 |
| ViewDeck | 이미지 보기, 90도 돌려 저장 |
| PlayDeck | 동영상 재생, 찍은 지점으로 정확히 이동, 90도 돌려 저장 |
| LingoDeck | Ctrl+C 두 번으로 번역 (PC 안에서 처리) |
| JapanGate | 일본 VPN 연결 |
| OTPVault | 인증 코드 복사 |
| Lighting | 본체 조명 제어 |

앱별 볼륨, 모니터 밝기와 끄기, CPU·메모리·GPU 표시도 있어요.

화면을 새로 만들 때 지킬 디자인 기준은 [docs/design.md](docs/design.md)에 있어요.

## 설정 파일 새로 올리기

저장소의 [`SGCtoys-settings.json`](SGCtoys-settings.json)은 2026년 12월 24일에 내보낸 설정이에요. 설정을 바꿔도 자동으로 올라가지 않아요. 대시보드 **일반 → 설정 내보내기**로 만든 파일로 저장소와 릴리스의 것을 바꿔 주세요.

## 직접 빌드하기

- `find\build.cmd`: 파일 색인 도우미 `SGCfind.exe` 만들기. 바꾸면 대시보드에서 다시 켜야 적용돼요.
- `build.cmd`: `SGCtoys.exe` 만들기. Windows에 들어 있는 컴파일러를 써요.
- `tools/make-setup.ps1`: 설치 파일을 `dist` 폴더에 만들기. `models` 폴더의 엔진 파일, winget으로 설치한 FFmpeg, Visual Studio의 C++ 런타임이 필요해요.

## 설치 파일에 같이 들어 있는 프로그램

| 프로그램 | 쓰는 곳 | 라이선스 |
|---|---|---|
| [FFmpeg](https://ffmpeg.org) ([gyan.dev](https://www.gyan.dev/ffmpeg/builds/) full 빌드) | RecDeck, PlayDeck, ViewDeck | GPL v3 |
| [mpv](https://github.com/mpv-player/mpv) (libmpv) | PlayDeck | GPL v2 이상 |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) | LingoDeck | MIT |

각 프로그램의 소스 코드는 위 주소에서 받을 수 있어요.
