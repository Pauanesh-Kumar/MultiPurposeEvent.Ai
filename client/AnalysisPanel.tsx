// React 19 + TypeScript. Organiser view: live statistics + AI generated report.
import { useEffect, useState } from "react";

const API = import.meta.env.VITE_API_URL ?? "http://localhost:5000";

type Stats = { count: number; averageScore: number; sentiments: Record<string, number>; topTopics: string[] };
type Report = { title: string; markdown: string };

export function AnalysisPanel({ eventId }: { eventId: string }) {
  const [stats, setStats] = useState<Stats | null>(null);
  const [report, setReport] = useState<Report | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    fetch(`${API}/api/events/${eventId}/feedback/summary`)
      .then(r => (r.ok ? r.json() : Promise.reject(new Error(`Request failed (${r.status})`))))
      .then(setStats)
      .catch(e => setError((e as Error).message));
  }, [eventId]);

  async function generate() {
    setBusy(true);
    setError("");
    try {
      const res = await fetch(`${API}/api/events/${eventId}/report`, { method: "POST" });
      if (!res.ok) throw new Error(`Request failed (${res.status})`);
      setReport(await res.json());
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }

  const max = Math.max(1, ...Object.values(stats?.sentiments ?? {}));

  return (
    <section>
      <h2>Feedback analysis</h2>
      {error && <p role="alert">{error}</p>}
      {stats && (
        <>
          <p>{stats.count} responses, average score {stats.averageScore}</p>
          {Object.entries(stats.sentiments).map(([label, n]) => (
            <div key={label} style={{ display: "flex", alignItems: "center", gap: 8 }}>
              <span style={{ width: 70 }}>{label}</span>
              <div style={{ height: 14, width: `${(n / max) * 200}px`, background: "currentColor", opacity: 0.5 }} />
              <span>{n}</span>
            </div>
          ))}
          <p>Top topics: {stats.topTopics.join(", ") || "none yet"}</p>
        </>
      )}
      <button onClick={generate} disabled={busy}>{busy ? "Writing report..." : "Generate AI report"}</button>
      {report && <pre style={{ whiteSpace: "pre-wrap" }}>{report.markdown}</pre>}
    </section>
  );
}
