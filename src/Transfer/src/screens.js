// A saved window position is only usable while part of the window is still on a
// monitor. A laptop that came back from a docking station, or a monitor that was
// unplugged, otherwise opens the window somewhere no screen reaches.
'use strict';

const MIN = { w: 80, h: 40 };
function fits(b, areas, min) {
  if (!b || !Array.isArray(areas) || !areas.length) return true;
  const m = min || MIN;
  return areas.some(a => {
    const ox = Math.min(b.x + b.width, a.x + a.width) - Math.max(b.x, a.x);
    const oy = Math.min(b.y + b.height, a.y + a.height) - Math.max(b.y, a.y);
    return ox >= m.w && oy >= m.h;
  });
}
module.exports = { fits, MIN };
