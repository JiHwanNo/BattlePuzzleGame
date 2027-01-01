"use strict";

const $ = id => document.getElementById(id);
const nav = document.querySelector("nav");
const preview = document.body.hasAttribute("data-preview");
const pageSize = 30;
const smallScreen = matchMedia("(max-width: 930px)");
const kinds = { guest: "게스트", linked: "연동 계정", dev: "개발 계정" };
const actions = {
  open: "게임 접속", lobby: "로비 복귀", pause: "일시정지", resume: "게임 재개", heartbeat: "진행 저장",
  place: "카드 배치", move: "카드 이동", recall: "카드 회수", next: "다음 도전", draw: "카드 뽑기",
  salvage: "카드 분해", upgrade: "카드 강화", fuse: "카드 합성", heal: "카드 치료",
  idle: "방치 보상 확인", claim: "방치 보상 수령", shop: "상점 이용", skin: "스킨 변경",
  packBuy: "팩 구매", packPick: "카드 선택", packSkip: "팩 자동 개봉", packDone: "개봉 결과 확인",
  enter: "대전 입장", finish: "대전 완주", retry: "무료 재도전", leagueJoin: "리그 참여",
  leagueClaim: "시즌 보상 수령", motion: "화면 전환 설정"
};
const numbers = new Intl.NumberFormat("ko-KR");
const dateTime = new Intl.DateTimeFormat("sv-SE", {
  timeZone: "Asia/Seoul", year: "numeric", month: "2-digit", day: "2-digit",
  hour: "2-digit", minute: "2-digit", second: "2-digit"
});

let key = "";
let launched = false;
let audit = false;
let query = "";
let offset = 0;
let selected = null;
let activeRead = null;
let detailRead = null;
let selectedUid = null;
let draft = null;
let sending = false;

function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function message(id, text = "") {
  $(id).textContent = text;
  $(id).hidden = !text;
}

function when(seconds) {
  return seconds > 0 && Number.isFinite(new Date(seconds * 1000).getTime())
    ? dateTime.format(seconds * 1000) : "기록 없음";
}

function balance(value) {
  return /^\d+$/.test(value) ? numbers.format(BigInt(value)) : "—";
}

function errorText(status) {
  switch (status) {
    case 400: return "입력값을 확인한 뒤 다시 시도하세요.";
    case 401: return launched ? "접속이 만료되었습니다. " + launchCommand() + "를 다시 실행하세요." : "관리자 키를 확인한 뒤 다시 연결하세요.";
    case 403: return "요청 권한이 없습니다. 관리자 키와 접속 주소를 확인하세요.";
    case 404: return "대상을 찾을 수 없습니다. 목록을 새로고침하세요.";
    case 409: return "계정 정보가 바뀌었거나 게임 요청이 처리 중입니다. 창을 닫고 새로고침한 뒤 다시 확인하세요.";
    case 503: return "관리 서버가 일시적으로 요청을 처리하지 못했습니다. 잠시 후 다시 시도하세요.";
    default: return "관리 서버에 연결할 수 없습니다. 서버 상태를 확인하고 다시 시도하세요.";
  }
}

// 키와 삭제 사유를 URL, 브라우저 저장소, 오류 문구에 넣지 않는다.
async function request(path, body, signal) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 15000);
  const cancel = () => controller.abort();
  signal?.addEventListener("abort", cancel, { once: true });
  try {
    const headers = { Authorization: "Bearer " + key, Accept: "application/json" };
    if (body) headers["Content-Type"] = "application/json";
    const response = await fetch(path, {
      method: body ? "POST" : "GET", headers, body: body ? JSON.stringify(body) : undefined,
      signal: controller.signal, cache: "no-store", credentials: "omit", redirect: "error"
    });
    if (!response.ok) throw new Error("request", { cause: response.status });
    const data = await response.json();
    if (path === "/admin/delete" && (response.status !== 202 || data?.ok !== true)) {
      throw new Error("response");
    }
    return data;
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener("abort", cancel);
  }
}

function resetDialog() {
  draft = null;
  $("deleteForm").reset();
  for (const id of ["targetName", "targetUid", "reviewReason", "deleteError"]) $(id).textContent = "";
}

function launchCommand() {
  return preview ? ".\\admin.cmd preview" : ".\\admin.cmd";
}

async function revokeSession(token, explicit) {
  try {
    const response = await fetch("/admin/logout", {
      method: "POST", headers: { Authorization: "Bearer " + token },
      keepalive: true, credentials: "omit", redirect: "error", signal: AbortSignal.timeout(8000)
    });
    if (response.status === 204) return;
  } catch {
    // 창을 닫거나 네트워크가 끊겨도 브라우저의 계정 정보는 즉시 비운다.
  }
  if (explicit && !key && !activeRead && !$("login").hidden) {
    message("loginError", "이 창에서 연결을 종료했습니다. 서버의 접속 권한은 만료될 때까지 남아 있을 수 있습니다.");
  }
}

function disconnect(error = "", explicit = false) {
  if (launched) {
    launched = false;
    revokeSession(key, explicit);
  }
  activityView.close();
  activeRead?.abort();
  activeRead = null;
  key = query = "";
  offset = 0;
  audit = false;
  $("dialog").close();
  resetDialog();
  $("key").value = $("query").value = "";
  $("rows").replaceChildren();
  $("historyRows").replaceChildren();
  select(null);
  $("environment").textContent = "로컬 전용";
  $("workspace").hidden = nav.hidden = $("logoutButton").hidden = true;
  $("login").hidden = false;
  document.title = "관리자 연결 · Battle Puzzle";
  message("notice");
  message("error");
  message("loginError", error);
  readBusy(false);
  if (!preview) $("key").focus();
}

function readBusy(value) {
  $("workspace").setAttribute("aria-busy", value);
  $("refresh").disabled = $("key").disabled = value;
  const connect = $("loginForm").querySelector("button");
  connect.disabled = value;
  connect.textContent = value ? "연결 중…" : "연결하기";
  if (value) $("prev").disabled = $("next").disabled = true;
}

function avatar(account) {
  let color = 0;
  for (const letter of account.uid) color = (color + letter.codePointAt(0)) % 4;
  const node = element("span", "avatar " + ["", "blue", "violet", "bronze"][color],
    Array.from(account.nickname || "?")[0].toUpperCase());
  node.setAttribute("aria-hidden", "true");
  return node;
}

function badge(account) {
  if (account.deleting) return element("span", "badge pending", "삭제 대기");
  if (account.active === null) return element("span", "badge active", "조회 전용");
  if (account.active) return element("span", "badge active", "처리 중");
  return element("span", "badge", "정상");
}

async function select(uid, explicit = false) {
  activityView.reset();
  detailRead?.abort();
  detailRead = null;
  selectedUid = uid;
  selected = null;
  for (const row of $("rows").children) {
    row.setAttribute("aria-pressed", row.dataset.uid === uid);
  }
  $("profile").hidden = true;
  $("remove").disabled = true;
  $("back").hidden = !uid || !smallScreen.matches;
  $("portrait").replaceChildren();
  $("profileHead").replaceChildren();
  for (const field of $("profile").querySelectorAll("code, b[id], strong[id], span[id], small[id], p")) {
    field.textContent = "";
  }
  message("detailEmpty", uid ? "계정 요약을 불러오는 중…" : "목록에서 계정을 선택하세요.");
  if (!uid) return;
  $("updated").textContent = "";
  if (explicit && smallScreen.matches) {
    $("detail").focus({ preventScroll: true });
  }
  const current = new AbortController();
  detailRead = current;
  try {
    const account = await request("/admin/accounts/" + encodeURIComponent(uid), null, current.signal);
    if (detailRead !== current) return;
    if (account?.uid !== uid || !Number.isSafeInteger(account.serverUtc) ||
        (!account.deleting && (account.revision > 0) !== !!account.progress)) {
      throw new Error("summary");
    }
    renderSummary(account);
    selected = account;
    $("updated").textContent = "조회 " + when(account.serverUtc).slice(-8) + " KST";
    $("detailEmpty").hidden = true;
    $("profile").hidden = false;
    activityView.show();
  } catch (error) {
    if (detailRead !== current) return;
    if ([401, 403].includes(error.cause)) disconnect(errorText(error.cause));
    else message("detailEmpty", errorText(error.cause));
  } finally {
    if (detailRead === current) {
      detailRead = null;
      if (explicit && smallScreen.matches && document.activeElement === $("detail")) {
        $("detail").scrollIntoView({ block: "start" });
      }
    }
  }
}

function renderSummary(account) {
  const progress = account.progress;
  $("portrait").append(avatar(account));
  $("profileHead").append(element("strong", "", account.nickname || "이름 없음"), badge(account));
  $("rows").querySelector('[aria-pressed="true"] .badge')?.replaceWith(badge(account));
  $("uid").textContent = account.uid;
  $("kind").textContent = kinds[account.kind] || "알 수 없음";
  $("providers").textContent = [account.google && "Google", account.apple && "Apple"].filter(Boolean).join(" · ");
  $("stage").textContent = progress?.stage > 0 ? numbers.format(progress.stage) : "기록 없음";
  $("revision").textContent = Number.isSafeInteger(account.revision) ? String(account.revision) : "확인 필요";
  $("resources").hidden = $("lastAction").hidden = !progress;
  if (progress) {
    message("noProgress");
    for (const field of ["gold", "freeGold", "paidGold", "dia", "freeDia", "paidDia", "lives"]) {
      const value = balance(progress[field]);
      $(field).textContent = value;
      $(field).classList.toggle("long-value", value.length > 11);
    }
    $("capacity").textContent = "/ " + progress.capacity;
    const next = when(progress.nextLifeAtUtc);
    const sameDay = next.slice(0, 10) === when(account.serverUtc).slice(0, 10);
    $("recharge").textContent = progress.nextLifeAtUtc
      ? "다음 충전 " + (sameDay ? next.slice(-8) : next.slice(5)) : "충전 완료";
    $("pending").textContent = (progress.pendingPuzzleGold === "0" ? "" : "+") + balance(progress.pendingPuzzleGold);
    $("actionName").textContent = Object.hasOwn(actions, progress.lastKind) ? actions[progress.lastKind] : "기타 행동";
    $("actionCode").textContent = progress.lastKind;
    $("lastSeen").textContent = when(progress.lastSeen) + " KST";
  } else {
    message("noProgress", account.deleting ? "삭제 대기 중인 계정입니다." : "아직 저장된 게임 진행 정보가 없습니다.");
  }
  updateRemoval(account);
}

function updateRemoval(account) {
  const dev = account.kind === "dev";
  const verified = Number.isSafeInteger(account.revision) && account.revision >= 0
    && Number.isSafeInteger(account.version) && account.version > 0
    && Object.hasOwn(kinds, account.kind) && !!account.uid;
  let state = dev ? "초기화하면 진행 기록이 지워집니다. 같은 UID로 다시 시작할 수 있습니다."
    : "계정을 삭제하면 다시 접속하거나 진행 기록을 복구할 수 없습니다.";
  if (!verified) state = "계정 정보를 확인할 수 없어 삭제할 수 없습니다.";
  if (account.needsRefresh) state = "목록을 새로고침한 후 다시 확인하세요.";
  if (account.active) state = "게임 요청을 처리 중입니다. 잠시 후 새로고침하세요.";
  if (account.deleting) state = "삭제 요청을 접수했습니다. 새로고침해 처리 상태를 확인하세요.";
  $("state").textContent = state;
  $("remove").closest(".danger-area").hidden = account.active === null;
  $("remove").disabled = account.active !== false || account.deleting || account.needsRefresh || !verified;
  $("remove").querySelector("span").textContent = dev ? "개발 계정 초기화" : "계정 삭제";
}

function renderAccounts(data, previous) {
  const items = data.items;
  const total = data.total;
  $("count").textContent = (query ? "검색 결과 " : "전체 계정 ") + numbers.format(total) + "개";
  $("resetQuery").hidden = !query;
  $("sort").hidden = !!query;
  $("range").textContent = items.length ? [offset + 1, offset + items.length].map(n => numbers.format(n)).join(" – ") + "개" : "";
  $("pageNumber").textContent = (Math.floor(offset / pageSize) + 1) + " / " + Math.max(1, Math.ceil(total / pageSize));
  $("prev").disabled = offset === 0;
  $("next").disabled = offset + items.length >= total;
  message("empty", items.length ? "" : query ? "일치하는 계정이 없습니다. UID나 닉네임을 확인하세요." : "등록된 계정이 없습니다.");
  for (const account of items) {
    const row = element("button", "grid account");
    row.dataset.uid = account.uid;
    const person = element("span", "person");
    const text = element("span");
    text.append(element("strong", "", account.nickname || "이름 없음"), element("code", "", account.uid));
    person.append(avatar(account), text);
    text.title = account.uid;
    const arrow = $("next").firstElementChild.cloneNode(true);
    row.append(person, badge(account), arrow);
    row.addEventListener("click", () => select(account.uid, true));
    $("rows").append(row);
  }
  const retained = items.find(item => item.uid === previous);
  select((retained || items[0])?.uid || null);
  if (retained) $("rows").querySelector('[aria-pressed="true"]').scrollIntoView({ block: "nearest" });
  else $("rows").scrollTop = 0;
}

function renderAudit(items) {
  message("auditEmpty", items.length ? "" : "아직 삭제 이력이 없습니다.");
  for (const entry of items) {
    const row = element("div", "log entry");
    const values = [when(entry.createdAt), entry.actor, entry.target, entry.reason];
    ["처리 시각", "처리자", "대상 UID 해시", "삭제 사유"].forEach((title, i) => {
      const cell = element("span");
      cell.append(element("span", "col-title", title), element(i === 2 ? "code" : "span", i === 3 ? "reason" : "", values[i]));
      row.append(cell);
    });
    $("historyRows").append(row);
  }
}

async function load({ feedback = "", keepSelection = false, focusTitle = false } = {}) {
  const previous = keepSelection ? selectedUid : null;
  activeRead?.abort();
  const current = new AbortController();
  activeRead = current;
  readBusy(true);
  message("notice", feedback);
  message("error");
  const loading = audit ? "auditEmpty" : "empty";
  message(loading, "불러오는 중…");
  $("rows").replaceChildren();
  $("historyRows").replaceChildren();
  select(null);
  for (const id of ["updated", "range", "pageNumber", "count"]) $(id).textContent = "";
  $("accounts").hidden = audit;
  $("audit").hidden = !audit;
  $("title").textContent = audit ? "감사 이력" : "계정 관리";
  message("subtitle", audit ? "최근 삭제 요청 50건 · 처리 시각은 한국 시간 기준입니다." : "");
  $("resetQuery").hidden = !query;
  $(audit ? "accountsTab" : "auditTab").removeAttribute("aria-current");
  $(audit ? "auditTab" : "accountsTab").setAttribute("aria-current", "page");
  try {
    const options = new URLSearchParams({ query, offset, limit: pageSize, compact: 1 });
    const data = await request(audit ? "/admin/audit" : "/admin/accounts?" + options, null, current.signal);
    if (activeRead !== current) return;
    if (!Array.isArray(data?.items)) throw new Error("response");
    if (audit) {
      renderAudit(data.items);
    } else {
      if (!data.items.length && offset > 0 && offset >= data.total) {
        offset = Math.floor(Math.max(0, data.total - 1) / pageSize) * pageSize;
        return load({ feedback });
      }
      renderAccounts(data, previous);
      $("environment").textContent = data.environment || "로컬 전용";
    }
    $("login").hidden = true;
    $("workspace").hidden = nav.hidden = $("logoutButton").hidden = false;
    document.title = $("title").textContent + " · Battle Puzzle";
    if (audit) $("updated").textContent = "조회 " + when(Date.now() / 1000).slice(-8) + " KST";
    if (focusTitle) $("title").focus();
  } catch (error) {
    if (activeRead !== current) return;
    if (!$("login").hidden || [401, 403].includes(error.cause)) {
      disconnect(errorText(error.cause));
      return;
    }
    message(loading, "데이터를 불러오지 못했습니다.");
    message("error", errorText(error.cause));
  } finally {
    if (activeRead === current) {
      activeRead = null;
      readBusy(false);
    }
  }
}

function validate() {
  const reason = $("reason").value.trim();
  const uid = $("confirmUid").value;
  const length = Array.from(reason).length;
  $("length").textContent = length + " / 120";
  $("confirmUid").setCustomValidity(uid === selected.uid ? "" : "선택한 계정의 UID와 일치하지 않습니다.");
  $("reason").setCustomValidity(/\p{Cc}/u.test(reason) ? "줄바꿈이나 제어 문자를 빼고 입력하세요."
    : length >= 2 && length <= 120 ? "" : "삭제 사유를 2~120자로 입력하세요.");
}

function openDelete() {
  if (!selected || $("remove").disabled || sending) return;
  resetDialog();
  const dev = selected.kind === "dev";
  $("dialogTitle").textContent = dev ? "개발 계정 초기화" : "계정 삭제";
  $("warning").textContent = $("state").textContent;
  $("targetName").textContent = selected.nickname || "이름 없음";
  $("targetUid").textContent = selected.uid;
  $("fields").hidden = false;
  $("review").hidden = true;
  $("confirm").textContent = dev ? "초기화 내용 검토" : "삭제 내용 검토";
  $("confirm").disabled = $("cancel").disabled = false;
  message("deleteError");
  validate();
  $("dialog").showModal();
  $("confirmUid").focus();
}

async function submitDelete(event) {
  event.preventDefault();
  if (sending || !selected || $("confirm").disabled) return;
  if (!draft) {
    validate();
    if (!$("deleteForm").reportValidity()) return;
    const { uid, version, revision, kind } = selected;
    draft = { uid, version, revision, confirmUid: $("confirmUid").value, reason: $("reason").value.trim() };
    $("fields").hidden = true;
    $("review").hidden = false;
    $("reviewReason").textContent = draft.reason;
    $("dialogTitle").textContent = kind === "dev" ? "이 계정을 초기화할까요?" : "이 계정을 영구 삭제할까요?";
    $("warning").textContent = kind === "dev" ? "지금까지의 진행 기록을 복구할 수 없습니다." : "접속이 즉시 차단됩니다. 삭제 요청은 되돌릴 수 없습니다.";
    $("confirm").textContent = kind === "dev" ? "초기화" : "영구 삭제";
    $("cancel").focus();
    return;
  }
  if (event.submitter !== $("confirm")) return;
  const target = selected;
  sending = true;
  $("confirm").disabled = $("cancel").disabled = true;
  $("confirm").textContent = "요청 중…";
  try {
    await request("/admin/delete", draft);
    if (!key || selected !== target) return;
    $("dialog").close();
    const result = target.kind === "dev" ? "초기화 요청을 접수했습니다. 같은 UID로 다시 시작할 수 있습니다."
      : "삭제 요청을 접수했습니다. 접속이 차단됐으며 데이터는 순차적으로 삭제됩니다.";
    load({ feedback: target.uid + " · " + result, focusTitle: true });
  } catch (error) {
    if (!key || selected !== target) return;
    if ([401, 403].includes(error.cause)) {
      disconnect(errorText(error.cause));
      return;
    }
    $("cancel").disabled = false;
    $("cancel").textContent = "닫기";
    $("confirm").textContent = "요청 종료";
    target.needsRefresh = true;
    updateRemoval(target);
    message("deleteError", [400, 404, 409].includes(error.cause) ? errorText(error.cause)
      : "처리 여부를 확인할 수 없습니다. 목록을 새로고침하고 감사 이력을 확인하세요.");
    $("cancel").focus();
  } finally {
    sending = false;
  }
}

$("loginForm").addEventListener("submit", event => {
  event.preventDefault();
  if (activeRead) return;
  key = $("key").value.trim();
  $("key").value = "";
  if (!key) return message("loginError", "관리자 키를 입력하세요.");
  message("loginError");
  load({ focusTitle: true });
});
$("searchForm").addEventListener("submit", event => {
  event.preventDefault();
  query = $("query").value.trim();
  offset = 0;
  load();
});
$("resetQuery").addEventListener("click", () => {
  $("query").value = "";
  $("searchForm").requestSubmit();
  $("query").focus();
});
$("refresh").addEventListener("click", () => load({ keepSelection: true }));
$("logoutButton").addEventListener("click", () => disconnect("", true));
$("accountsTab").addEventListener("click", () => {
  audit = false;
  load({ focusTitle: true });
});
$("auditTab").addEventListener("click", () => {
  activityView.close();
  audit = true;
  load({ focusTitle: true });
});
$("prev").addEventListener("click", () => {
  offset = Math.max(offset - pageSize, 0);
  load({ focusTitle: true });
});
$("next").addEventListener("click", () => {
  offset += pageSize;
  load({ focusTitle: true });
});
$("copyUid").addEventListener("click", async () => {
  const target = selected;
  try {
    await navigator.clipboard.writeText(target.uid);
    if (target === selected) message("notice", "UID를 복사했습니다.");
  } catch {
    if (target === selected) message("error", "UID를 선택해 직접 복사하세요.");
  }
});
$("back").addEventListener("click", () => $("rows").querySelector('[aria-pressed="true"]')?.focus());
smallScreen.addEventListener("change", () => $("back").hidden = !selectedUid || !smallScreen.matches);
$("remove").addEventListener("click", openDelete);
$("deleteForm").addEventListener("input", validate);
$("deleteForm").addEventListener("submit", submitDelete);
$("cancel").addEventListener("click", () => $("dialog").close());
$("dialog").addEventListener("cancel", event => {
  if (sending) event.preventDefault();
});
$("dialog").addEventListener("close", () => {
  $("cancel").textContent = "취소";
  resetDialog();
});
window.addEventListener("pagehide", () => disconnect());
window.addEventListener("DOMContentLoaded", async () => {
  disconnect();
  if (preview) {
    $("loginForm").hidden = true;
    $("loginTitle").textContent = "조회 전용 어드민";
    $("loginTitle").nextElementSibling.textContent = "프로젝트 루트에서 " + launchCommand() + "를 실행하면 자동으로 연결됩니다.";
    $("login").querySelector(".hint").hidden = true;
    $("loginForm").after($("loginError"));
  }
  if (!location.hash.startsWith("#launch=")) return;
  const code = location.hash.slice(8);
  history.replaceState(null, "", location.pathname);
  if (!/^[A-F0-9]{64}$/.test(code)) return;
  const current = new AbortController();
  activeRead = current;
  readBusy(true);
  try {
    key = code;
    const result = await request("/admin/launch", {}, current.signal);
    if (current.signal.aborted) return;
    if (!/^[A-F0-9]{64}$/.test(result.token)) throw new Error("launch");
    key = result.token;
    launched = true;
    load({ focusTitle: true });
  } catch {
    if (!current.signal.aborted) disconnect("바로 접속할 수 없습니다. " + launchCommand() + "를 다시 실행하세요.");
  }
});
