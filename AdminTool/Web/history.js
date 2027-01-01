"use strict";

const activityView = (() => {
  const rewards = {
    FreeGold: "무료 골드", PaidGold: "유료 골드", FreeDia: "무료 다이아", PaidDia: "유료 다이아",
    Lives: "라이프", AllCardPoint: "황금 모래", CardPoint: "모래"
  };
  let open = false;
  let reading = null;
  let cursors = [];
  let page = null;

  function reset() {
    reading?.abort();
    reading = page = null;
    cursors = [];
    $("requestId").value = $("category").value = "";
    $("events").replaceChildren();
    $("receiptDetails").replaceChildren();
    $("eventPages").hidden = true;
    $("anchor").textContent = $("activityDate").textContent = "";
    message("eventsStatus");
  }

  function show() {
    const account = selected;
    $("accounts").classList.toggle("with-history", open);
    $("summaryTab").setAttribute("aria-pressed", !open);
    $("activityTab").setAttribute("aria-pressed", open);
    $("activity").hidden = $("miniBalances").hidden = !open || !account?.progress;
    if ($("activity").hidden) return;
    $("miniGold").textContent = balance(account.progress.gold);
    $("miniDia").textContent = balance(account.progress.dia);
    $("miniLives").textContent = balance(account.progress.lives) + " / " + account.progress.capacity;
    $("anchor").textContent = "최근 기록 기준　#" + account.revision;
    $("activityDate").textContent = when(account.serverUtc).slice(0, 10).replaceAll("-", ". ") + " KST";
    loadPage([]);
  }

  function switchView(value) {
    if (open === value) return;
    reset();
    open = value;
    show();
  }

  function icon(id) {
    const svg = $("next").firstElementChild.cloneNode(true);
    svg.firstElementChild.setAttribute("href", "#" + id);
    return svg;
  }

  function change(value) {
    if (!/^-?\d+$/.test(value)) return "—";
    const amount = BigInt(value);
    return (amount > 0n ? "+" : "") + numbers.format(amount);
  }

  function actionName(kind) {
    if (!kind) return "행동 이력 없음";
    return Object.hasOwn(actions, kind) ? actions[kind] : "기타 행동";
  }

  function eventRow(item) {
    const row = element("button", "event");
    row.dataset.revision = item.revision;
    const type = item.kind || "";
    let symbol = "history";
    if (type.startsWith("pack") || type === "draw") symbol = "pack";
    if (["enter", "finish", "retry", "leagueJoin"].includes(type)) symbol = "match";
    if (["lobby", "open", "claim", "shop", "leagueClaim"].includes(type)) symbol = "coin";
    const mark = element("span", "marker " + symbol);
    mark.append(icon(symbol));
    const label = element("span");
    const time = when(item.utc);
    const today = time.slice(0, 10) === when(selected.serverUtc).slice(0, 10);
    label.append(element("strong", "", actionName(type)),
      element("small", "", (today ? time.slice(-8) : time) + "　#" + item.revision));
    const amounts = element("span", "amounts");
    const net = change(item.goldChange);
    const color = net.startsWith("+") ? "gain" : net.startsWith("-") ? "loss" : "";
    amounts.append(element("b", color, net), element("small", "", balance(item.gold) + " G"));
    amounts.title = "골드 순증감 / 처리 후 잔액";
    row.append(mark, label, amounts, icon("arrow"));
    row.addEventListener("click", () => {
      $("requestId").value = "";
      if (item.requestId) lookup(item.requestId);
      else {
        reading?.abort();
        showReceipt(item, page.latestRevision);
        focusReceipt();
      }
    });
    return row;
  }

  function highlight(revision) {
    for (const row of $("events").children) {
      row.setAttribute("aria-pressed", row.dataset.revision === String(revision));
    }
  }

  function describe(item) {
    const lines = [];
    if (item.puzzleGold && item.puzzleGold !== "0") {
      lines.push("대전 완주 보상 " + balance(item.puzzleGold) + "골드가 무료 골드에 반영됐습니다.");
    }
    if (item.kind === "finish" && item.pendingPuzzleGold != null) {
      lines.push("완주 후 미정산 골드 " + balance(item.pendingPuzzleGold) + " G");
    }
    for (const grant of item.rewards || []) {
      const unit = grant.unitKey ? grant.unitKey + " " : "";
      lines.push(unit + (rewards[grant.currency] || "기타 보상") + " +" + balance(grant.amount));
    }
    if (item.season) {
      for (const [key, name] of [["dia", "무료 다이아"], ["gold", "무료 골드"], ["sand", "황금 모래"]]) {
        if (item.season[key] !== "0") lines.push("시즌 보상 " + name + " +" + balance(item.season[key]));
      }
    }
    if (item.cards?.length) lines.push("획득 카드　" + item.cards.join(", "));
    if (item.packCount > 0) {
      const result = item.kind === "packBuy" ? "팩 구매 · 골드 순증감 " + change(item.goldChange) + " G" : "팩 개봉 결과 확인";
      lines.push(item.packCount + result);
    }
    if (!item.kind) lines.push("행동명이 저장되지 않아 골드 순증감을 확인할 수 없습니다.");
    if (!lines.length) lines.push("골드 순증감　" + change(item.goldChange) + " G");
    return lines.join("\n");
  }

  function showReceipt(item, latest) {
    highlight(item.revision);
    const details = $("receiptDetails");
    const heading = element("div", "receipt-heading");
    heading.append(element("h2", "", item.requestId ? "승인 영수증" : "행동 상세"),
      element("span", item.requestId ? "approved" : "unavailable", item.requestId ? "✓  승인 완료" : "승인 기록 없음"));
    const title = element("div", "receipt-title");
    title.append(element("strong", "", actionName(item.kind)));
    if (item.kind) title.append(element("code", "", item.kind));
    title.append(element("span", "hint", when(item.utc) + " KST"));
    const changes = element("div", "changes");
    for (const [label, revision] of [[item.requestId ? "최초 승인 번호" : "기록 변경 번호", item.revision], ["현재 변경 번호", latest]]) {
      const block = element("div", "hint", label);
      block.append(element("strong", "", "#" + revision));
      if (changes.children.length) changes.append(icon("arrow"));
      changes.append(block);
    }
    const facts = element("dl", "facts");
    for (const [label, value] of [
      ["처리 후 골드", balance(item.gold)],
      ["무료 / 유료", balance(item.freeGold) + " / " + balance(item.paidGold)],
      ["미정산 골드", balance(item.pendingPuzzleGold)],
      ["다이아 / 라이프", balance(item.dia) + " / " + balance(item.lives)]
    ]) {
      facts.append(element("dt", "", label), element("dd", "", value));
    }
    details.replaceChildren(heading, title, element("p", "payout", describe(item)), changes, facts);
    if (latest !== selected.revision) {
      details.append(element("p", "hint", "상단 잔액과 목록은 #" + selected.revision + " 기준입니다. 새로고침하면 최신 기록을 볼 수 있습니다."));
    }
    if (!item.requestId) return;
    const id = element("div", "receipt-id");
    const copy = element("button");
    copy.setAttribute("aria-label", "요청 ID 복사");
    copy.append(icon("copy"));
    const status = element("span", "hint", "요청 ID");
    copy.addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(item.requestId);
        status.textContent = "요청 ID를 복사했습니다.";
      } catch {
        status.textContent = "요청 ID를 선택해 직접 복사하세요.";
      }
    });
    id.append(status, element("code", "", item.requestId), copy);
    details.append(id);
  }

  function focusReceipt() {
    if (!$("toEvents").offsetWidth) return;
    $("receipt").focus({ preventScroll: true });
    $("receipt").scrollIntoView({ block: "start" });
  }

  async function read(path, render, failure) {
    reading?.abort();
    const current = new AbortController();
    reading = current;
    const { uid, version } = selected;
    try {
      const result = await request("/admin/accounts/" + encodeURIComponent(uid) + path, null, current.signal);
      if (current.signal.aborted) return;
      if (result.uid !== uid || result.version !== version || !Number.isSafeInteger(result.latestRevision)
          || result.latestRevision < selected.revision) throw new Error("stale", { cause: 409 });
      render(result);
    } catch (error) {
      if (current.signal.aborted) return;
      if ([401, 403].includes(error.cause)) disconnect(errorText(error.cause));
      else if (error.cause === 409) {
        select(null);
        $("updated").textContent = "";
        message("detailEmpty", "계정이 변경되었습니다. 새로고침하세요.");
      } else failure(error.cause);
    } finally {
      if (reading === current) reading = null;
    }
  }

  function loadPage(next) {
    const params = new URLSearchParams({
      version: selected.version, throughRevision: selected.revision, kind: $("category").value, limit: 20
    });
    if (next.length) params.set("beforeRevision", next.at(-1));
    $("requestId").value = "";
    $("requestId").disabled = $("receiptSearch").querySelector("button").disabled = true;
    $("eventPages").hidden = true;
    $("events").replaceChildren();
    $("receiptDetails").replaceChildren();
    page = null;
    message("eventsStatus", "기록을 불러오는 중…");
    read("/history?" + params, result => {
      cursors = next;
      page = result;
      const rows = result.items.map(eventRow);
      $("events").replaceChildren(...rows);
      $("events").scrollTop = 0;
      $("requestId").disabled = $("receiptSearch").querySelector("button").disabled = false;
      message("eventsStatus", rows.length ? "" : "조건에 맞는 기록이 없습니다.");
      $("eventPage").textContent = (next.length + 1) + "페이지";
      $("eventPages").hidden = !result.hasMore && !next.length;
      $("newer").disabled = !next.length;
      $("older").disabled = !result.hasMore;
      if (rows.length) showReceipt(result.items[0], result.latestRevision);
    }, status => {
      message("eventsStatus", errorText(status));
      const retry = element("button", "", "다시 조회");
      retry.addEventListener("click", () => loadPage(next));
      $("eventsStatus").append(retry);
    });
  }

  function lookup(id) {
    reading?.abort();
    highlight(null);
    const details = $("receiptDetails");
    const fail = text => {
      details.replaceChildren(element("p", "empty", text));
      focusReceipt();
    };
    if (!/^(?:[a-f\d]{32}|[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12})$/i.test(id)) {
      return fail("요청 ID는 32자리 16진수 또는 하이픈이 포함된 UUID로 입력하세요.");
    }
    details.replaceChildren(element("p", "empty", "영수증을 조회하는 중…"));
    read("/receipts/" + id + "?version=" + selected.version, result => {
      page.latestRevision = result.latestRevision;
      showReceipt(result.item, result.latestRevision);
      const row = $("events").querySelector('[aria-pressed="true"]');
      if (row) row.scrollIntoView({ block: "nearest" });
      focusReceipt();
    }, status => fail(status === 404 ? "승인 기록 없음 · 이 계정에 해당 요청 ID의 영수증이 없습니다." : errorText(status)));
  }

  for (const [code, title] of Object.entries(actions)) $("actionOptions").append(new Option(title, code));
  $("summaryTab").addEventListener("click", () => switchView(false));
  $("activityTab").addEventListener("click", () => switchView(true));
  $("category").addEventListener("change", () => loadPage([]));
  $("older").addEventListener("click", () => loadPage([...cursors, page.items.at(-1).revision]));
  $("newer").addEventListener("click", () => loadPage(cursors.slice(0, -1)));
  $("toEvents").addEventListener("click", () => ($("events").querySelector('[aria-pressed="true"]') || $("requestId")).focus());
  $("receiptSearch").addEventListener("submit", event => {
    event.preventDefault();
    lookup($("requestId").value.trim());
  });
  $("requestId").addEventListener("input", () => {
    reading?.abort();
    if (!$("requestId").value && page?.items.length) showReceipt(page.items[0], page.latestRevision);
    else {
      highlight(null);
      $("receiptDetails").replaceChildren();
    }
  });

  return { reset, show, close: () => switchView(false) };
})();
