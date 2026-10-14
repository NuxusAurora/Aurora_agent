import {test} from "node:test";
import assert from "node:assert/strict";
import {readFileSync} from "node:fs";
import {runInNewContext} from "node:vm";

const source = readFileSync(new URL("../../src/Aurora.Gateway/Auth/logo-motion.js", import.meta.url), "utf8");
function fixture({reducedMotion = false, logos = 1} = {}) {
 let now = 0, next = 1;
 const frames = new Map(), listeners = new Map();
 class Element { matches() { return false; } }
 class Input extends Element { type = "text"; readOnly = false; }
 class Textarea extends Element {}
 const marks = Array.from({length:logos}, () => ({style:{removeProperty(name) { delete this[name === "will-change" ? "willChange" : name]; }}}));
 const listen = (type, callback) => { const list = listeners.get(type) || []; list.push(callback); listeners.set(type, list); };
 const document = {hidden:false, querySelectorAll:() => marks, addEventListener:listen};
 const reduced = {matches:reducedMotion, addEventListener:listen};
 runInNewContext(source, {document, window:{addEventListener:listen}, matchMedia:() => reduced,
  Element, HTMLInputElement:Input, HTMLTextAreaElement:Textarea, performance:{now:() => now},
  requestAnimationFrame:callback => { const id = next++; frames.set(id, callback); return id; }, cancelAnimationFrame:id => frames.delete(id)});
 const emit = (type, event = {}) => { for (const callback of listeners.get(type) || []) callback(event); };
 const advance = duration => { for (let elapsed = 0; elapsed < duration;) { const step = Math.min(16, duration - elapsed); now += step; elapsed += step; const ready = [...frames.values()]; frames.clear(); ready.forEach(callback => callback(now)); } };
 const angle = () => Number(/rotate\(([^)]+)deg\)/.exec(marks[0]?.style.transform || "rotate(0deg)")[1]);
 return {marks, frames, emit, advance, angle, document, reduced, input:new Input(), Input, Textarea, Element};
}

test("idle has no frame; first text edit starts and idle eventually stops", () => {
 const f = fixture(); assert.equal(f.frames.size, 0);
 f.emit("input", {target:f.input}); f.advance(160); assert.ok(f.angle() > 5);
 f.advance(2500); assert.equal(f.frames.size, 0); assert.equal(f.marks[0].style.willChange, undefined);
 assert.equal(f.marks[0].style.transform, undefined); assert.equal(f.angle(), 0);
 const angle = f.angle(); f.advance(1000); assert.equal(f.angle(), angle);
});
test("slow and fast typing return to the upright triangle without a final jump", () => {
 for (const interval of [100, 600]) {
  const f = fixture(); for(let i = 0; i < 8; i++) { f.emit("input", {target:f.input}); f.advance(interval); }
  let previous = f.angle();
  for (let elapsed = 0; f.frames.size && elapsed < 3000; elapsed += 16) {
   f.advance(16); const current = f.angle();
   // A 120-degree symmetric pose is visually identical when transform is cleared.
   const visualStep = Math.abs((current - previous + 540) % 120 - 60);
   assert.ok(visualStep < 12, `discontinuous frame: ${visualStep}`); previous = current;
  }
  assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0); assert.equal(f.marks[0].style.transform, undefined);
 }
});
test("stopping keeps rotating forwards with steadily falling speed until upright", () => {
 for (const interval of [70, 120, 350, 600]) {
  const f = fixture();
  for (let i = 0; i < 7; i++) { f.emit("input", {target:f.input}); f.advance(interval); }
  f.emit("input", {target:f.input}); f.advance(192);
  let previous = f.angle(), previousStep = Infinity, travelled = 0;
  for (let elapsed = 0; f.frames.size && elapsed < 3500; elapsed += 16) {
   f.advance(16); const current = f.angle();
   const step = (current - previous + 540) % 120 - 60;
   assert.ok(step >= -1e-7, `rotated backwards: ${step}`);
   assert.ok(step <= previousStep + 1e-7, `sped up while stopping: ${previousStep} -> ${step}`);
   if (f.frames.size) assert.ok(step > 0, "paused before the final upright pose");
   travelled += step; previous = current; previousStep = step;
  }
  assert.ok(travelled > 20); assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
 }
});
test("typing during the return continues from the current angle", () => {
 const f = fixture(); f.emit("input", {target:f.input}); f.advance(900);
 const before = f.angle(); assert.ok(before > 0); assert.equal(f.frames.size, 1);
 f.emit("input", {target:f.input}); assert.equal(f.angle(), before);
 f.advance(16); assert.ok(Math.abs((f.angle() - before + 540) % 360 - 180) < 5);
 f.advance(3500); assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
});
test("moving between editable inputs preserves angle and the shared animation", () => {
 const f = fixture(); f.emit("input", {target:f.input}); f.advance(160);
 const before = f.angle(), next = new f.Input(); next.type = "password";
 Object.defineProperty(next, "value", {get() {throw new Error("read password");}});
 f.emit("focusout", {target:f.input, relatedTarget:next});
 assert.equal(f.frames.size, 1); assert.equal(f.angle(), before);
 f.advance(16); assert.ok(Math.abs((f.angle() - before + 540) % 360 - 180) < 5);
 f.emit("input", {target:next}); f.advance(100); assert.ok(f.angle() > before);
 f.advance(2600); assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
});
test("tabbing during the return preserves easing for textarea and editable content", () => {
 for (const kind of ["textarea", "contenteditable"]) {
  const f = fixture(); f.emit("input", {target:f.input}); f.advance(900);
  const next = kind === "textarea" ? new f.Textarea() : new f.Element();
  if (kind === "contenteditable") next.isContentEditable = true;
  const before = f.angle(); f.emit("focusout", {target:f.input, relatedTarget:next});
  assert.equal(f.frames.size, 1); assert.equal(f.angle(), before);
  f.advance(16); assert.ok(Math.abs((f.angle() - before + 540) % 120 - 60) < 5);
  f.advance(2600); assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
 }
});
test("focus leaving editable fields still cleans up for non-text, readonly and disabled destinations", () => {
 for (const kind of ["button", "readonly", "disabled", "checkbox", "none"]) {
  const f = fixture(); f.emit("input", {target:f.input}); f.advance(160);
  const next = kind === "none" ? null : kind === "button" ? new f.Element() : new f.Input();
  if (kind === "readonly") next.readOnly = true;
  if (kind === "disabled") next.matches = () => true;
  if (kind === "checkbox") next.type = "checkbox";
  f.emit("focusout", {target:f.input, relatedTarget:next});
  assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
 }
});
test("fast input turns substantially faster than slow input", () => {
 function distance(interval) { const f = fixture(); for(let i = 0; i < 2400 / interval; i++) {f.emit("input", {target:f.input}); f.advance(interval);} f.emit("input", {target:f.input}); const start = f.angle(); f.advance(100); return (f.angle() - start + 360) % 360; }
 assert.ok(distance(100) > distance(600) * 2);
});
test("rapid input is bounded and duplicate events do not add an impulse", () => {
 const f = fixture(); for(let i = 0; i < 100; i++) { f.emit("input", {target:f.input}); f.advance(20); }
 const start = f.angle(); f.advance(100); assert.ok((f.angle() - start + 360) % 360 <= 60.01);
 const a = fixture(), b = fixture(); a.emit("input", {target:a.input}); b.emit("input", {target:b.input}); b.emit("input", {target:b.input}); a.advance(200); b.advance(200); assert.equal(a.angle(), b.angle());
});
test("password, paste and IME timing never read input content", () => {
 const f = fixture(); f.input.type = "password";
 Object.defineProperty(f.input, "value", {get() {throw new Error("read password");}});
 const event = {target:f.input, isComposing:true, inputType:"insertFromPaste"};
 Object.defineProperty(event, "data", {get() {throw new Error("read text");}});
 f.emit("input", event); f.advance(100); f.emit("input", event); f.advance(100); assert.ok(f.angle() > 0);
});
test("textarea, editable content and all marks share one animation frame", () => {
 const f = fixture({logos:2}); f.emit("input", {target:new f.Textarea()}); f.advance(100);
 assert.equal(f.marks[0].style.transform, f.marks[1].style.transform); assert.equal(f.frames.size, 1);
 f.emit("blur"); const editable = new f.Element(); editable.isContentEditable = true;
 f.emit("input", {target:editable}); f.advance(100); assert.ok(f.angle() > 0);
});
test("read-only, disabled and non-text controls never start motion", () => {
 const f = fixture(); f.input.readOnly = true; f.emit("input", {target:f.input}); f.input.readOnly = false;
 f.input.matches = () => true; f.emit("input", {target:f.input}); f.input.matches = () => false;
 for (const type of ["checkbox", "range", "date", "file"]) { f.input.type = type; f.emit("input", {target:f.input}); }
 f.emit("input", {target:{}}); assert.equal(f.frames.size, 0);
});
for (const boundary of ["blur", "focusout", "submit", "visibilitychange", "pagehide"]) test(`${boundary} clears frame and presentation state`, () => {
 const f = fixture(); f.emit("input", {target:f.input}); f.advance(100);
 if (boundary === "visibilitychange") f.document.hidden = true;
 f.emit(boundary); assert.equal(f.frames.size, 0); assert.equal(f.marks[0].style.transform, undefined);
 f.advance(100); assert.equal(f.angle(), 0);
});
test("pagehide suspends input; BFCache pageshow permits a fresh animation", () => {
 const f = fixture(); f.emit("pagehide"); f.emit("input", {target:f.input}); assert.equal(f.frames.size, 0);
 f.emit("pageshow"); f.emit("input", {target:f.input}); f.advance(100); assert.ok(f.angle() > 0);
});
test("reduced motion stops immediately and can be toggled at runtime", () => {
 const f = fixture({reducedMotion:true}); f.emit("input", {target:f.input}); assert.equal(f.frames.size, 0);
 f.reduced.matches = false; f.emit("change"); f.emit("input", {target:f.input}); f.advance(100); assert.ok(f.angle() > 0);
 f.reduced.matches = true; f.emit("change"); assert.equal(f.frames.size, 0); assert.equal(f.angle(), 0);
});
test("pages without a brand mark install no animation", () => {
 const f = fixture({logos:0}); f.emit("input", {target:f.input}); assert.equal(f.frames.size, 0);
});
