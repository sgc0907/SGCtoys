// 설정: %APPDATA%\SGCtoys\settings.json
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SGCtoys
{
    [DataContract]
    class Settings
    {
        // ---- 모듈 켜기/끄기 ----
        [DataMember] public bool KeyLayerEnabled;
        [DataMember] public bool RightWinOff;          // KeyLayer: 오른쪽 Win(Super) 키 끄기
        [DataMember] public bool VolumeOsdEnabled;
        [DataMember] public bool PasteImageEnabled;
        [DataMember] public bool VpnEnabled;
        [DataMember] public bool CaptureEnabled;
        [DataMember] public bool MixerEnabled;
        [DataMember] public bool BrightnessEnabled;
        [DataMember] public bool TaskbarWheelVolume;   // TaskbarTweaks: 작업 표시줄 휠 = 음량
        [DataMember] public bool TaskbarMiddleClose;   // TaskbarTweaks: 가운데 클릭 = 창 닫기
        [DataMember] public bool ZipEnabled;           // ZipDeck: 탐색기 우클릭 압축·풀기 메뉴
        [DataMember] public bool FreeEnabled;          // FreeDeck: 삭제를 막는 프로그램 찾아 끝내기
        [DataMember] public bool ViewEnabled;          // ViewDeck: 이미지 뷰어
        [DataMember] public bool PlayEnabled;          // PlayDeck: 동영상 플레이어
        [DataMember] public double PlayStep;           // ← →로 움직이는 초
        [DataMember] public bool PlayNext;             // 끝나면 다음 동영상
        [DataMember] public bool LingoEnabled;         // LingoDeck: Ctrl+C 두 번 = 번역
        [DataMember] public bool SongEnabled;          // SongDeck: 재생 중인 곡
        [DataMember] public bool SongWidget;           //  작업 표시줄 위젯
        [DataMember] public bool SongOnChange;         //  곡이 바뀌면 창 띄우기
        [DataMember] public bool UpdateCheck;          // 새 버전이 있는지 가끔 GitHub에서 확인
        [DataMember] public bool SongLike;             //  Spotify 곡에 좋아요 버튼
        [DataMember] public bool SongMouse;            //  독 옆 곡 정보에서 휠 = 곡 넘기기, 휠 버튼 = 재생·멈춤
        [DataMember] public bool SongOnVolume;         //  볼륨 키에도 띄우기
        // 아래는 기본 꺼짐 (FluentFlyout에서도 꺼 두고 쓰던 기능)
        [DataMember] public bool SongBars, SongBarsCentered;       // 소리 막대, 가운데에서 위아래로
        [DataMember] public bool SongWidgetProgress;   //  위젯 아래쪽에 재생 막대
        [DataMember] public bool SongWidgetScroll;     //  긴 제목 흐르기
        [DataMember] public int SongWidth;             //  곡 정보의 좌우 길이 (px, 100% 배율 기준)
        [DataMember] public bool SongHidePaused;       //  멈추면 위젯 숨기기
        [DataMember] public bool SongPauseOthers;      //  새로 재생하면 다른 앱 멈추기
        [DataMember] public bool SongAlwaysShow;       //  곡 창 계속 띄우기
        [DataMember] public bool SongCompact;          //  작은 곡 창
        [DataMember] public bool SongFilter, SongFilterOnly;       // 앱 골라 보기, true = 적은 앱만 / false = 적은 앱 빼고
        [DataMember] public string SongFilterApps;     //  쉼표로 구분
        [DataMember] public bool LockKeysEnabled;      // LockFlyout
        [DataMember] public bool LockKeyCaps, LockKeyNum, LockKeyScroll, LockKeyInsert, LockKeyHangul;
        [DataMember] public bool CatMeterEnabled;      // CatMeter: 트레이 고양이 + CPU·RAM·GPU
        [DataMember] public bool TalkEnabled;          // TalkDeck: 카카오톡 광고 가리기
        [DataMember] public bool NoticeSpotEnabled;    // NoticeSpot: 알림을 오른쪽 위로
        [DataMember] public bool SnapGlideEnabled;     // SnapGlide: 창 자석 붙기와 미끄러짐
        [DataMember] public bool DockEnabled;          // DockBar: Mac 스타일 독
        [DataMember] public List<string> DockPins;     // 비어 있으면(null) Windows 작업 표시줄에 고정한 앱
        [DataMember] public List<string> TrayOrder;    // 숨긴 아이콘 순서 (끌어서 바꾼 대로)
        [DataMember] public bool TrayRainbow;          // 숨긴 아이콘을 무지개색 순서로
        [DataMember] public int DockStart;             // 시작 단추 앞에 있는 고정한 앱 수. -1이면 맨 끝
        [DataMember] public int DockPad, DockEdge, DockTop; // 독 안쪽 여백, 아래 빈칸, 위 빈칸 (px)
        [DataMember] public bool DockIme;              // 시계 옆에 입력 언어(가/A)
        [DataMember] public bool DockClockEnabled;     // DockClock: 독 시계 고치기
        [DataMember] public int DockClockSize;         //  %, 70~140
        [DataMember] public bool DockClockSeconds, DockClockDate;
        [DataMember] public bool GlassLookEnabled;     // GlassLook: 유리판 값 고치기
        [DataMember] public int GlassClear, GlassBlur, GlassRim, GlassBend, GlassShade; // 투명도, 흐림(0~200), 테두리 빛, 굴절, 그림자 (0~100)
        [DataMember] public bool SizeEnabled;          // SizeDeck: 탐색기에 폴더 크기
        [DataMember] public bool SyncEnabled;          // SyncDeck: Syncthing 켜기 + 트레이 상태
        [DataMember] public string SyncHome;           // 비우면 SyncTrayzor가 쓰던 자리
        [DataMember] public bool CatMeterPlaced;       // 처음 한 번 작업 표시줄에 꺼내 놓았는지
        [DataMember] public bool LightingWithMonitorOff; // Lighting: 모니터 끄기 때 팬·그래픽카드 조명도 끄기

        // ---- 공통 ----
        // 이 프로그램이 앞에 있으면 키 입력을 건드리지 않고 그대로 통과시킨다 (게임 안티치트 대비)
        [DataMember] public List<string> ExcludedProcesses;

        // ---- 볼륨 표시 ----
        [DataMember] public int VolumeStep;           // %
        [DataMember] public int OsdShowMs;
        [DataMember] public string OsdPosition;       // BottomRight, BottomLeft, TopRight, TopLeft
        [DataMember] public bool VolumeFollowsExclusion;
        [DataMember] public bool VolumeShowOnAnyChange; // 볼륨 키 말고 다른 경로로 바뀐 음량도 표시

        // ---- KeyLayer 키 배치 ----
        [DataMember] public List<LayerBinding> CapsLayer;
        [DataMember] public List<AppHotkey> AppHotkeys;

        // ---- OTPVault ----
        [DataMember] public string OtpHotkey;         // 즐겨찾기 코드 복사 단축키 (예: "F3", "Ctrl+Shift+O"), 빈 문자열 = 끔

        // ---- FindDeck ----
        [DataMember] public bool FindEnabled;
        [DataMember] public string FindHotkey;        // 검색 창 열기 (예: "Alt+Space"), 빈 문자열 = 끔

        // ---- RecDeck ----
        [DataMember] public bool RecordEnabled;
        [DataMember] public string RecordHotkey;      // 녹화 시작·중지 (예: "Shift+F1"), 빈 문자열 = 끔
        [DataMember] public bool RecordSound;         // PC 소리
        [DataMember] public bool RecordMic;           // 마이크
        [DataMember] public bool RecordCursor;        // 마우스 포인터도 찍기 (기본 꺼짐)
        [DataMember] public int RecordFps;
        [DataMember] public string RecordDir;         // 빈 문자열 = 바탕화면

        // ---- LingoDeck ----
        [DataMember] public string LingoKoreanTo;     // 한국어를 옮길 언어 (en, ja …)
        [DataMember] public bool LingoHot;           // SGCtoys가 켜질 때 번역 모델도 띄워 두기
        [DataMember] public int LingoIdleMinutes;     // 안 쓰면 모델을 내리는 시간

        // ---- 이미지 붙여넣기 ----
        [DataMember] public string PasteFilePrefix;

        public Settings() { SetDefaults(); }

        [OnDeserializing]
        void OnDeserializing(StreamingContext c) { SetDefaults(); }

        void SetDefaults()
        {
            KeyLayerEnabled = true;
            VolumeOsdEnabled = true;
            PasteImageEnabled = true;
            VpnEnabled = true;
            CaptureEnabled = true;
            MixerEnabled = true;
            BrightnessEnabled = true;
            TaskbarWheelVolume = true;
            TaskbarMiddleClose = true;
            ZipEnabled = true; FreeEnabled = true;
            ViewEnabled = true;
            PlayEnabled = true; PlayStep = 1;
            LingoEnabled = true;
            CatMeterEnabled = true;
            SongEnabled = SongWidget = SongOnChange = SongOnVolume = SongMouse = SongLike = true; SongWidth = 316; UpdateCheck = true;
            SongFilterApps = "";
            LockKeyCaps = LockKeyNum = LockKeyScroll = LockKeyInsert = LockKeyHangul = true; // LockKeysEnabled는 꺼짐
            RecordEnabled = true;
            DockPad = DockEdge = DockTop = 8; DockIme = true; DockClockSize = 100; DockClockSeconds = DockClockDate = true;
            GlassClear = GlassRim = GlassBend = GlassShade = 50; GlassBlur = 100;
            FindEnabled = true;
            FindHotkey = "Alt+Space";
            RecordHotkey = "Shift+F1";
            RecordSound = true;
            RecordFps = 60;
            LingoKoreanTo = "en";
            LingoIdleMinutes = 3; LingoHot = true;
            LightingWithMonitorOff = true;
            ExcludedProcesses = new List<string> { "EternalReturn.exe" };
            VolumeStep = 2;
            OsdShowMs = 1500;
            OsdPosition = "BottomRight";
            VolumeFollowsExclusion = true;
            VolumeShowOnAnyChange = true;
            PasteFilePrefix = "Snip_";
            OtpHotkey = "F3";
            CapsLayer = KeyLayerDefaults.Layer();
            AppHotkeys = KeyLayerDefaults.Apps();
        }

        // ---------------------------------------------------------------
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SGCtoys");
        public static readonly string FilePath = Path.Combine(Dir, "settings.json");

        public static Settings Current { get; private set; }
        public static event Action Changed;

        public static void Load()
        {
            Settings s = null;
            try
            {
                if (File.Exists(FilePath))
                    using (var fs = File.OpenRead(FilePath))
                        s = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(fs);
            }
            catch { s = null; } // 깨진 파일이면 기본값
            Current = s ?? new Settings();
            Current.Normalize();
        }

        void Normalize()
        {
            if (ExcludedProcesses == null) ExcludedProcesses = new List<string>();
            DockPad = Math.Max(0, Math.Min(40, DockPad)); DockEdge = Math.Max(0, Math.Min(60, DockEdge)); DockTop = Math.Max(0, Math.Min(60, DockTop)); DockClockSize = Math.Max(70, Math.Min(140, DockClockSize)); GlassClear = Math.Max(0, Math.Min(100, GlassClear)); GlassBlur = Math.Max(0, Math.Min(200, GlassBlur)); GlassRim = Math.Max(0, Math.Min(100, GlassRim)); GlassBend = Math.Max(0, Math.Min(100, GlassBend)); GlassShade = Math.Max(0, Math.Min(100, GlassShade));
            SongWidth = Math.Max(240, Math.Min(640, SongWidth));
            VolumeStep = Math.Max(1, Math.Min(20, VolumeStep));
            OsdShowMs = Math.Max(300, Math.Min(10000, OsdShowMs));
            if (string.IsNullOrEmpty(OsdPosition)) OsdPosition = "BottomRight";
            if (PasteFilePrefix == null) PasteFilePrefix = "";
            if (OtpHotkey == null) OtpHotkey = "";
            if (SongFilterApps == null) SongFilterApps = "";
            if (RecordHotkey == null) RecordHotkey = "";
            if (RecordFps != 30) RecordFps = 60;
            if (Lingo.Index(LingoKoreanTo) < 1) LingoKoreanTo = "en";
            if (CapsLayer == null) CapsLayer = KeyLayerDefaults.Layer();
            if (AppHotkeys == null) AppHotkeys = KeyLayerDefaults.Apps();
            CapsLayer.RemoveAll(b => b == null);
            AppHotkeys.RemoveAll(h => h == null);
        }

        // 설정을 바꾼 뒤 호출: 저장하고 구독자(트레이·모듈)에 알린다
        public static void Save()
        {
            Current.Normalize();
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                using (var fs = File.Create(tmp))
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
                    new DataContractJsonSerializer(typeof(Settings)).WriteObject(w, Current);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch { }
            var h = Changed;
            if (h != null) h();
        }
    }
}
