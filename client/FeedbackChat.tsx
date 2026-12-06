// React 19 + TypeScript. Feedback chat with AI sentiment, plus streaming Q&A (RAG).
import { useState } from "react";

const API = import.meta.env.VITE_API_URL ?? "http://localhost:5000";

type Msg = { role: "user" | "bot"; text: string };
type Analysis = { sentiment: string; score: number; topics: string[]; summary: string };

async function streamAnswer(question: string, eventId: string, onToken: (t: string) => void) {
  const res = await fetch(`${API}/api/ask/stream`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ question, eventId }),
  });
  if (!res.ok || !res.body) throw new Error(`Request failed (${res.status})`);

  const reader = res.body.getReader();
  const decoder = new TextDecoder();
  let buffer = "";
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    const events = buffer.split("\n\n");
    buffer = events.pop() ?? "";                       // keep the incomplete tail
    for (const e of events) {
      const data = e.split("\n").filter(l => l.startsWith("data:")).map(l => l.slice(5).replace(/^ /, "")).join("\n");
      if (data) onToken(data);
    }
  }
}

export function FeedbackChat({ eventId }: { eventId: string }) {
  const [mode, setMode] = useState<"feedback" | "ask">("feedback");
  const [input, setInput] = useState("");
  const [busy, setBusy] = useState(false);
  const [messages, setMessages] = useState<Msg[]>([]);

  const push = (m: Msg) => setMessages(prev => [...prev, m]);

  async function send() {
    const text = input.trim();
    if (!text || busy) return;
    setInput("");
    setBusy(true);
    push({ role: "user", text });

    try {
      if (mode === "feedback") {
        const res = await fetch(`${API}/api/feedback`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ eventId, text }),
        });
        if (!res.ok) throw new Error(`Request failed (${res.status})`);
        const a: Analysis = await res.json();
        push({ role: "bot", text: `Thanks! Detected: ${a.sentiment}. Summary: ${a.summary}` });
      } else {
        push({ role: "bot", text: "" });
        await streamAnswer(text, eventId, token =>
          setMessages(prev => prev.map((m, i) => (i === prev.length - 1 ? { ...m, text: m.text + token } : m))));
      }
    } catch (e) {
      push({ role: "bot", text: `Sorry, something went wrong. (${(e as Error).message})` });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section style={{ maxWidth: 520, margin: "0 auto" }}>
      <div role="tablist">
        <button onClick={() => setMode("feedback")} aria-pressed={mode === "feedback"}>Give feedback</button>
        <button onClick={() => setMode("ask")} aria-pressed={mode === "ask"}>Ask a question</button>
      </div>

      <div aria-live="polite" style={{ minHeight: 240 }}>
        {messages.map((m, i) => (
          <p key={i} style={{ textAlign: m.role === "user" ? "right" : "left" }}>{m.text}</p>
        ))}
      </div>

      <form onSubmit={e => { e.preventDefault(); void send(); }}>
        <input value={input} onChange={e => setInput(e.target.value)} maxLength={1000}
               placeholder={mode === "feedback" ? "How was the event?" : "Ask about this event"} />
        <button disabled={busy}>{busy ? "..." : "Send"}</button>
      </form>
    </section>
  );
}
