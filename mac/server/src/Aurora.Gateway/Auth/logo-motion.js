"use strict";
// Presentation only. Observe event timing without inspecting text or credentials.
(() => {
 const marks = [...document.querySelectorAll('img[src="/admin/logo.svg"]')];
 if (!marks.length) return;
 const reduced = matchMedia("(prefers-reduced-motion: reduce)");
 let active = true, frame = 0, lastFrame = 0, lastInput = null;
 let rate = 0, speed = 0, angle = 0, coast = null;

 function reset() {
  if (frame) cancelAnimationFrame(frame);
  frame = 0; lastInput = null; rate = speed = angle = 0; coast = null;
  for (const mark of marks) { mark.style.removeProperty("transform"); mark.style.removeProperty("will-change"); }
 }
 function tick(now) {
  frame = 0;
  if (!active || document.hidden || reduced.matches) { reset(); return; }
  const delta = Math.min(Math.max(now - lastFrame, 0), 64) / 1000; lastFrame = now;
  if (!coast && now - lastInput >= 180 && speed > 0) {
   // Plan the stopping point while still moving, always ahead of this pose.
   const target = Math.ceil((angle + speed * .35) / 120) * 120;
   coast = {from:angle, target, speed, duration:2 * (target - angle) / speed, elapsed:0};
  }
  if (coast) {
   coast.elapsed = Math.min(coast.duration, coast.elapsed + delta);
   const progress = coast.elapsed / coast.duration;
   // Same entry velocity, continuous clockwise braking, zero velocity at upright.
   speed = coast.speed * (1 - progress);
   angle = (coast.from + (coast.target - coast.from) * (2 * progress - progress * progress)) % 360;
   if (progress === 1) { reset(); return; }
  } else {
   const target = Math.min(600, Math.max(96, rate * 48));
   speed += (target - speed) * (1 - Math.exp(-delta / (target > speed ? .07 : .13)));
   angle = (angle + speed * delta) % 360;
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
  lastInput = now; coast = null;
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
