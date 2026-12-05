const fhirHeaders = { "Content-Type": "application/fhir+json" };

async function loadSample(name) {
  const res = await fetch(`samples/${name}`);
  return res.text();
}

async function submitSample(name) {
  await fetch("fhir/Claim/$submit", { method: "POST", headers: fhirHeaders, body: await loadSample(name) });
  await refresh();
}

async function runCrd() {
  const res = await fetch("cds-services/prior-auth-check", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: await loadSample("crd-order-sign.json"),
  });
  const { cards } = await res.json();
  const host = document.getElementById("cards");
  host.replaceChildren(...cards.map(card => {
    const el = document.createElement("div");
    el.className = `card ${card.indicator}`;
    el.append(text("strong", card.summary), text("p", card.detail));
    return el;
  }));
}

async function decide(id, sequence, decision) {
  await fetch(`api/requests/${id}/items/${sequence}/decision`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ decision }),
  });
  await refresh();
}

function formatDuration(seconds) {
  if (seconds < 60) return `${Math.round(seconds)} s`;
  if (seconds < 3600) return `${Math.round(seconds / 60)} min`;
  return `${(seconds / 3600).toFixed(1)} h`;
}

function text(tag, value, className) {
  const el = document.createElement(tag);
  el.textContent = value;
  if (className) el.className = className;
  return el;
}

function renderRequest(r) {
  const box = document.createElement("article");
  box.className = "request";

  const head = document.createElement("div");
  head.className = "request-head";
  head.append(
    text("strong", `${r.claimIdentifier} · ${r.patientName}`),
    text("span", r.status, `status ${r.status.toLowerCase().replace(/\s+/g, "-")}`),
  );
  box.append(head);

  const timing = r.decisionSeconds === null
    ? "Waiting on clinical review"
    : r.decisionSeconds < 1
      ? "Decided automatically at submission"
      : `Final decision ${formatDuration(r.decisionSeconds)} after submission`;
  box.append(text("p", timing, "muted"));

  const table = document.createElement("table");
  table.innerHTML = "<thead><tr><th>#</th><th>Service</th><th>Decision</th><th>Reason</th><th>Auth number</th><th></th></tr></thead>";
  const body = document.createElement("tbody");
  for (const item of r.items) {
    const row = document.createElement("tr");
    row.append(
      text("td", item.sequence),
      text("td", `${item.code} ${item.display ?? ""}`),
      text("td", item.decision, `decision ${item.decision.toLowerCase()}`),
      text("td", item.reason),
      text("td", item.authNumber ?? ""),
    );
    const actions = document.createElement("td");
    if (item.decision === "Pended") {
      for (const [label, value] of [["Approve", "approve"], ["Deny", "deny"]]) {
        const button = text("button", label, "small");
        button.onclick = () => decide(r.id, item.sequence, value);
        actions.append(button);
      }
    }
    row.append(actions);
    body.append(row);
  }
  table.append(body);
  box.append(table);

  const timeline = document.createElement("ol");
  timeline.className = "timeline";
  for (const e of r.events) {
    timeline.append(text("li", `${new Date(e.at).toLocaleTimeString()}  ${e.text}`));
  }
  box.append(timeline);
  return box;
}

async function refresh() {
  const requests = await (await fetch("api/requests")).json();
  const host = document.getElementById("requests");
  if (requests.length === 0) {
    host.innerHTML = '<p class="muted">No requests yet.</p>';
    return;
  }
  host.replaceChildren(...requests.map(renderRequest));
}

document.getElementById("crd").onclick = runCrd;
for (const button of document.querySelectorAll("[data-sample]")) {
  button.onclick = () => submitSample(button.dataset.sample);
}
refresh();
