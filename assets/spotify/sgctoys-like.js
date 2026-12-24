// SGCtoys의 SongDeck에서 Spotify 좋아요를 켜고 끄게 해 주는 Spicetify 확장.
// 이 PC 안의 SGCtoys(127.0.0.1)하고만 이야기한다. 보내는 것은 지금 곡의 주소, 제목, 좋아요 여부뿐이다.
(function sgctoysLike() {
    const S = window.Spicetify, lib = S && S.Platform && S.Platform.LibraryAPI;
    if (!lib || !S.Player || !S.Player.addEventListener) { setTimeout(sgctoysLike, 500); return; }
    let ws = null, last = "", asked = 0;
    const item = () => (S.Player.data && S.Player.data.item) || null;
    async function liked(uri) {
        try { const r = await lib.contains(uri), v = Array.isArray(r) ? r[0] : r; if (typeof v === "boolean") return v; } catch (e) { }
        return !!S.Player.getHeart();
    }
    async function tell(force) {
        if (!ws || ws.readyState !== 1) return;
        const it = item(), uri = it ? it.uri || "" : "", can = /^spotify:(track|episode):/.test(uri), mine = ++asked, on = can && await liked(uri);
        if (mine !== asked || !ws || ws.readyState !== 1) return; // 묻는 사이에 곡이 바뀌었다
        const s = JSON.stringify({ uri: uri, title: it ? it.name || (it.metadata && it.metadata.title) || "" : "", can: can, liked: on });
        if (force || s !== last) { last = s; ws.send(s); }
    }
    async function take(text) {
        try { const m = JSON.parse(text); if (/^spotify:(track|episode):/.test(m.uri)) await lib[m.like ? "add" : "remove"]({ uris: [m.uri] }); } catch (e) { console.error("[SGCtoys]", e); }
        tell(true); // 안 됐으면 원래 상태를 다시 알려 준다
    }
    function connect() {
        try { ws = new WebSocket("ws://127.0.0.1:47813/like"); } catch (e) { setTimeout(connect, 5000); return; }
        ws.onopen = () => tell(true); ws.onmessage = e => take(e.data); ws.onclose = () => { ws = null; last = ""; setTimeout(connect, 5000); };
    }
    S.Player.addEventListener("songchange", () => tell(false));
    setInterval(() => tell(false), 2000); // Spotify 안에서 누른 좋아요도 따라간다
    connect();
})();
