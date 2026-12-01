const { test } = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const script = fs.readFileSync("Fraternitas/wwwroot/scripture-listen.js", "utf8");

function setup(supported = true) {
    const spoken = [], events = {};
    let cancelled = 0;
    function passage(reference, texts) {
        const controls = { hidden: true }, status = { textContent: "" };
        const button = { textContent: "Listen", dataset: { reference },
            setAttribute() {}, addEventListener(_, fn) { this.click = fn; } };
        return { controls, status, button, querySelector: s => ({
            "[data-scripture-listen]": controls, "[data-scripture-speak]": button,
            "[data-scripture-status]": status })[s],
            querySelectorAll: () => texts.map(textContent => ({ textContent })) };
    }
    const a = passage("Luke 1:26", ["First verse.", "Second verse. ".repeat(25)]);
    const b = passage("Luke 2:1", ["Another passage."]);
    const window = { addEventListener: (name, fn) => events[name] = fn };
    if (supported) {
        window.speechSynthesis = { getVoices: () => [{ lang: "en-US", localService: true }],
            speak: u => spoken.push(u), cancel: () => { cancelled++; } };
        window.SpeechSynthesisUtterance = class { constructor(text) { this.text = text; } };
    }
    vm.runInNewContext(script, { window, document: { querySelectorAll: () => [a, b] } });
    return { a, b, spoken, events, cancelled: () => cancelled };
}

test("no autoplay; sequential chunks read only Scripture at a calm pace", () => {
    const { a, spoken } = setup();
    assert.equal(a.controls.hidden, false);
    assert.equal(spoken.length, 0);
    a.button.click();
    assert.equal(spoken.length, 1);
    assert.equal(spoken[0].rate, 0.85);
    assert.equal(spoken[0].voice.localService, true);
    for (let i = 0; i < spoken.length; i++) spoken[i].onend();
    assert.ok(spoken.length > 1);
    assert.ok(spoken.every(u => u.text.length <= 220));
    assert.equal(spoken.map(u => u.text).join(" "), ("First verse. " + "Second verse. ".repeat(25)).trim());
    assert.equal(a.status.textContent, "Reading complete.");
});

test("switching and stopping invalidate stale callbacks; navigation cancels", () => {
    const { a, b, spoken, events, cancelled } = setup();
    a.button.click();
    const first = spoken[0];
    b.button.click();
    first.onend();
    first.onerror();
    assert.equal(spoken.length, 2);
    assert.equal(a.button.textContent, "🔊 Listen to Scripture");
    assert.equal(b.button.textContent, "■ Stop reading");
    b.button.click();
    assert.equal(b.status.textContent, "Reading stopped.");
    spoken[1].onend();
    assert.equal(spoken.length, 2);
    a.button.click();
    events.pagehide();
    assert.equal(cancelled(), 3);
    assert.equal(a.button.textContent, "🔊 Listen to Scripture");
});

test("errors restore the control; unsupported browsers keep controls hidden", () => {
    const { a, spoken } = setup();
    a.button.click();
    spoken[0].onerror();
    assert.match(a.status.textContent, /Unable to play/);
    assert.equal(a.button.textContent, "🔊 Listen to Scripture");
    assert.equal(setup(false).a.controls.hidden, true);
});
