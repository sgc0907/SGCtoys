// YouTube titles are links, so dragging over one drags the link or opens the video.
// Here a drag that starts on title text selects it, and only a still click opens the video.
(function () {
  'use strict';

  var SLOP = 4;       // pixels the mouse may wobble and still count as a click
  var press = null;   // where the left button went down on a title
  var dragged = false;

  // The link under the mouse, if the mouse is on its text (not on a thumbnail).
  function titleLink(e) {
    var t = e.target;
    if (!t || !t.closest) return null;
    var a = t.closest('a[href]');
    if (!a || t.closest('img, yt-image, ytd-thumbnail, yt-thumbnail-view-model, button')) return null;
    if (!/\/(watch|shorts|playlist|live)\b/.test(a.getAttribute('href'))) return null;
    return a.textContent.trim() ? a : null;
  }

  function selectable(a, t) {
    a.draggable = false;
    for (var n = t; n; n = n.parentElement) {
      n.style.setProperty('user-select', 'text', 'important');
      n.style.setProperty('-webkit-user-drag', 'none', 'important');
      if (n === a) break;
    }
  }

  window.addEventListener('pointerdown', function (e) {
    press = null;
    dragged = false;
    if (e.button !== 0 || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey) return;
    var a = titleLink(e);
    if (!a) return;
    selectable(a, e.target);
    press = { x: e.clientX, y: e.clientY };
  }, true);

  window.addEventListener('pointermove', function (e) {
    if (!press || !(e.buttons & 1)) return;
    if (Math.abs(e.clientX - press.x) > SLOP || Math.abs(e.clientY - press.y) > SLOP) dragged = true;
  }, true);

  window.addEventListener('dragstart', function (e) {
    if (press) e.preventDefault();
  }, true);

  window.addEventListener('click', function (e) {
    var stop = press && dragged && e.detail > 0;
    press = null;
    dragged = false;
    if (!stop) return;
    e.preventDefault();
    e.stopImmediatePropagation();
  }, true);
})();
