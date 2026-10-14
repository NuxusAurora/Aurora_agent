"use strict";
// Presentation only. Observe event timing without inspecting text or credentials.
(() => {
 const marks = [...document.querySelectorAll('img[src="/admin/logo.svg"]')];
 if (!marks.length) return;
 const reduced = matchMedia("(prefers-reduced-motion: reduce)");
 let active = true, frame = 0, lastFrame = 0, lastInput = null;
 let rate = 0, speed = 0, angle = 0, settling = null;

 function reset() {
  if (frame) cancelAnimationFrame(frame);
  frame = 0; lastInput = null; rate = speed = angle = 0; settling = null;
  for (const mark of marks) { mark.style.removeProperty("transform"); mark.style.removeProperty("will-change"); }
 }
 function tick(now) {
  frame = 0;
  if (!active || document.hidden || reduced.matches) { reset(); return; }
  const delta = Math.min(Math.max(now - lastFrame, 0), 64) / 1000; lastFrame = now;
  if (settling) {
   const progress = Math.min(1, (now - settling.started) / 420);
   const eased = progress * progress * (3 - 2 * progress);
   angle = (settling.start + (settling.target - settling.start) * eased + 360) % 360;
   if (progress === 1) { reset(); return; }
  } else {
   const idle = Math.max(0, now - lastInput - 180);
   const target = Math.min(600, Math.max(96, rate * 48)) * Math.exp(-idle / 220);
   speed += (target - speed) * (1 - Math.exp(-delta / (target > speed ? .07 : .13)));
   angle = (angle + speed * delta) % 360;
   if (target < .2 && speed < .5) {
    speed = 0;
    // The three outer triangles have the same upright shape every 120 degrees.
    settling = {started:now, start:angle, target:Math.round(angle / 120) * 120};
   }
  }
  for (const mark of marks) mark.style.transform = `rotate(${angle}deg)`;
  frame = requestAnimationFrame(tick);
 }
 function editableField(field) {
  if (!(field instanceof Element) || field.matches(":disabled") || field.readOnly) return false;
  const textInput = field instanceof HTMLInputElement && ["text", "search", "email", "url", "tel", "password", "number"].includes(field.type);
  return textInput || field instanceof HTMLTextAreaElement || field.isContentEditable;
 }
 function input(event) {
  if (!active || document.hidden || reduced.matches || !editableField(event.target)) return;
  const now = performance.now(), interval = lastInput === null ? Infinity : now - lastInput;
  // Autofill bursts and duplicate IME commit events count as one input impulse.
  if (interval < 12) return;
  rate = interval > 1000 ? 3 : rate * .6 + (1000 / Math.max(70, interval)) * .4;
  lastInput = now; settling = null;
  if (!frame) {
   lastFrame = now;
   for (const mark of marks) mark.style.willChange = "transform";
   frame = requestAnimationFrame(tick);
  }
 }
 document.addEventListener("input", input);
 document.addEventListener("submit", reset, true);
 document.addEventListener("focusout", event => { if (!editableField(event.relatedTarget)) reset(); });
 document.addEventListener("visibilitychange", () => { if (document.hidden) reset(); });
 window.addEventListener("blur", reset);
 window.addEventListener("pagehide", () => { active = false; reset(); });
 window.addEventListener("pageshow", () => { active = true; reset(); });
 reduced.addEventListener("change", reset);
})();
