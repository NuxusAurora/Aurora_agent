"use strict";
// Decorative only: owns its canvas, pointer state and animation cleanup.
(() => {
 const canvas = document.createElement("canvas"); canvas.className = "starfield"; canvas.setAttribute("aria-hidden", "true"); document.body.prepend(canvas);
 const context = canvas.getContext("2d"); if (!context) { canvas.remove(); return; }
 const reduced = matchMedia("(prefers-reduced-motion: reduce)");
 let width = 0, height = 0, stars = [], frame = 0, lastDraw = 0, active = true;
 let targetX = 0, targetY = 0, offsetX = 0, offsetY = 0;
 function draw() {
  context.clearRect(0, 0, width, height);
  const points = stars.map(star => ({...star, x:star.x + offsetX * star.depth, y:star.y + offsetY * star.depth}));
  for (let i = 0; i < points.length; i++) {
   const a = points[i]; let linked = 0;
   for (let j = i + 1; j < points.length && linked < 2; j++) {
    const b = points[j], distance = Math.hypot(a.x - b.x, a.y - b.y);
    if (distance > 165) continue;
    context.beginPath(); context.moveTo(a.x, a.y); context.lineTo(b.x, b.y);
    context.strokeStyle = `rgba(196,211,221,${.09 * (1 - distance / 165)})`; context.lineWidth = .7; context.stroke(); linked++;
   }
   context.beginPath(); context.arc(a.x, a.y, a.radius, 0, Math.PI * 2); context.fillStyle = `rgba(214,225,232,${a.opacity})`; context.fill();
  }
 }
 function stop() { if (frame) cancelAnimationFrame(frame); frame = 0; }
 function tick(now) {
  frame = 0; if (!active || document.hidden || reduced.matches) return;
  if (now - lastDraw >= 30) {
   lastDraw = now; offsetX += (targetX - offsetX) * .13; offsetY += (targetY - offsetY) * .13; draw();
  }
  if (Math.abs(targetX - offsetX) + Math.abs(targetY - offsetY) > .02) frame = requestAnimationFrame(tick);
 }
 function start() { if (!frame && active && !document.hidden && !reduced.matches) frame = requestAnimationFrame(tick); }
 function resize() {
  width = innerWidth; height = innerHeight; const ratio = Math.min(devicePixelRatio || 1, 2);
  canvas.width = Math.round(width * ratio); canvas.height = Math.round(height * ratio); context.setTransform(ratio, 0, 0, ratio, 0, 0);
  const count = Math.max(20, Math.min(100, Math.round(width * height / 19000)));
  stars = Array.from({length:count}, () => ({x:Math.random() * width, y:Math.random() * height, depth:.35 + Math.random() * .65, radius:.7 + Math.random() * .65, opacity:.22 + Math.random() * .22}));
  draw();
 }
 function pointer(event) {
  if (event.pointerType !== "mouse" || reduced.matches) return;
  targetX = (event.clientX / width - .5) * 16; targetY = (event.clientY / height - .5) * 16; start();
 }
 function resetPointer() { targetX = targetY = 0; start(); }
 function motionChanged() { stop(); offsetX = offsetY = targetX = targetY = 0; draw(); }
 window.addEventListener("resize", resize); window.addEventListener("pointermove", pointer, {passive:true});
 document.documentElement.addEventListener("pointerleave", resetPointer); window.addEventListener("blur", resetPointer);
 reduced.addEventListener("change", motionChanged);
 document.addEventListener("visibilitychange", () => { if (document.hidden) stop(); else { draw(); start(); } });
 window.addEventListener("pagehide", () => { active = false; stop(); });
 window.addEventListener("pageshow", () => { active = true; resize(); start(); });
 resize();
})();
