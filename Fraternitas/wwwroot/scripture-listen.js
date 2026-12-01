// Native browser speech only. No server audio, no autoplay, no Blazor circuit.
(() => {
    "use strict";
    const synth = window.speechSynthesis;
    if (!synth || typeof window.SpeechSynthesisUtterance !== "function") return;

    let active = null;
    function reset(session, message = "") {
        session.button.textContent = "🔊 Listen to Scripture";
        session.button.setAttribute("aria-label", "Listen to " + session.reference);
        session.status.textContent = message;
    }
    function stop(message = "") {
        const previous = active;
        active = null; // Ignore callbacks from a cancelled utterance.
        if (!previous) return;
        reset(previous, message);
        synth.cancel();
    }

    // Short utterances avoid common long-text interruptions in browser engines.
    function chunks(text) {
        const result = [];
        let part = "";
        for (const word of text.trim().split(/\s+/)) {
            if (part && part.length + word.length + 1 > 220) {
                result.push(part);
                part = "";
            }
            part += (part ? " " : "") + word;
        }
        if (part) result.push(part);
        return result;
    }

    function next(session) {
        if (active !== session) return;
        if (session.index >= session.parts.length) {
            active = null;
            reset(session, "Reading complete.");
            return;
        }
        try {
            const utterance = new window.SpeechSynthesisUtterance(session.parts[session.index++]);
            session.utterance = utterance; // Keep a strong reference until completion.
            utterance.lang = session.voice?.lang || "en-US";
            utterance.rate = 0.85;
            if (session.voice) utterance.voice = session.voice;
            utterance.onend = () => {
                if (active === session && session.utterance === utterance) next(session);
            };
            utterance.onerror = () => {
                if (active === session && session.utterance === utterance)
                    stop("Unable to play Scripture. Please try again or read the text below.");
            };
            synth.speak(utterance);
        } catch {
            if (active === session) stop("Speech is unavailable on this device.");
        }
    }

    for (const passage of document.querySelectorAll("[data-scripture-passage]")) {
        const controls = passage.querySelector("[data-scripture-listen]");
        const button = passage.querySelector("[data-scripture-speak]");
        const status = passage.querySelector("[data-scripture-status]");
        if (!controls || !button || !status) continue;
        const text = Array.from(passage.querySelectorAll("[data-scripture-text]"),
            verse => verse.textContent.trim()).filter(Boolean).join(" ");
        const parts = chunks(text);
        if (!parts.length) continue;
        controls.hidden = false;
        button.addEventListener("click", () => {
            if (active?.button === button) {
                stop("Reading stopped.");
                return;
            }
            stop();
            const voices = synth.getVoices();
            const voice = voices.find(v => v.localService && /^en-US$/i.test(v.lang))
                || voices.find(v => v.localService && /^en(?:-|$)/i.test(v.lang));
            const session = { button, status, reference: button.dataset.reference, parts, index: 0, voice };
            active = session;
            button.textContent = "■ Stop reading";
            button.setAttribute("aria-label", "Stop reading " + session.reference);
            status.textContent = "Reading aloud…";
            next(session);
        });
    }
    window.addEventListener("pagehide", () => stop());
})();
