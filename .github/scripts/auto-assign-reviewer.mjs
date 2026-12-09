// Tự request một reviewer khi PR Ready for review mà chưa có ai (CONTRIBUTING.md, Bước 7).
//
// Dùng trong workflow `auto-assign-reviewer.yml`. Cần các biến môi trường:
//   GH_TOKEN   token có quyền pull-requests: write
//   REPO       owner/repo
//   PR_NUMBER  số PR
// Danh sách thành viên đọc từ `.github/reviewers.txt`. Người được chọn là người đang có ít review
// request chưa xử lý nhất trên các PR đang mở; hoà thì chọn ngẫu nhiên. Không chọn chủ PR.

import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { pathToFileURL } from "node:url";

/** Mỗi dòng một GitHub login; bỏ dòng trống và phần sau dấu `#`. */
export function parseMembers(text) {
  return text
    .split(/\r?\n/)
    .map((line) => line.replace(/#.*/, "").trim())
    .filter((line) => line.length > 0);
}

/**
 * Xếp các thành viên theo thứ tự nên được request: ít review đang chờ nhất trước, hoà thì ngẫu nhiên.
 * @param {{ members: string[], author: string, load: Map<string, number>, random?: () => number }} input
 * @returns {string[]} đã bỏ chủ PR và trùng lặp (không phân biệt hoa thường)
 */
export function rankCandidates({ members, author, load, random = Math.random }) {
  const lower = (login) => login.toLowerCase();
  const pending = new Map();
  for (const [login, count] of load) {
    pending.set(lower(login), (pending.get(lower(login)) ?? 0) + count);
  }
  const seen = new Set([lower(author)]);
  const candidates = [];
  for (const login of members) {
    if (seen.has(lower(login))) continue;
    seen.add(lower(login));
    candidates.push({ login, count: pending.get(lower(login)) ?? 0, tie: random() });
  }
  candidates.sort((a, b) => a.count - b.count || a.tie - b.tie);
  return candidates.map((candidate) => candidate.login);
}

/**
 * PR nào thì bỏ qua, không tự gán reviewer.
 * @returns {string | null} lý do bỏ qua, hoặc null nếu cần gán
 */
export function skipReason({ pr, reviews }) {
  if (pr.state !== "open") return "PR đã đóng";
  if (pr.draft) return "PR đang là Draft";
  if (pr.user.type === "Bot" || pr.user.login.endsWith("[bot]")) return "PR của bot";
  if (pr.requested_reviewers.length > 0 || (pr.requested_teams ?? []).length > 0) {
    return "PR đã có reviewer";
  }
  if (reviews.some((review) => review.user && review.user.login !== pr.user.login)) {
    return "PR đã có người review";
  }
  return null;
}

function gh(args) {
  return execFileSync("gh", args, { encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
}

function main() {
  const { REPO, PR_NUMBER } = process.env;
  if (!REPO || !PR_NUMBER) {
    console.error("Thiếu biến môi trường REPO hoặc PR_NUMBER");
    process.exit(2);
  }
  const members = parseMembers(readFileSync(".github/reviewers.txt", "utf8"));

  const pr = JSON.parse(gh(["api", `repos/${REPO}/pulls/${PR_NUMBER}`]));
  const reviews = JSON.parse(gh(["api", `repos/${REPO}/pulls/${PR_NUMBER}/reviews`]));
  const reason = skipReason({ pr, reviews });
  if (reason) {
    console.log(`Bỏ qua: ${reason}.`);
    return;
  }

  // Số review request chưa xử lý của mỗi người trên các PR đang mở (không tính PR Draft).
  const lines = gh([
    "api",
    "--paginate",
    `repos/${REPO}/pulls?state=open&per_page=100`,
    "--jq",
    ".[] | select(.draft | not) | .requested_reviewers[].login",
  ])
    .split("\n")
    .filter((line) => line.length > 0);
  const load = new Map();
  for (const login of lines) load.set(login, (load.get(login) ?? 0) + 1);

  const candidates = rankCandidates({ members, author: pr.user.login, load });
  if (candidates.length === 0) {
    console.log("Không có thành viên nào trong .github/reviewers.txt để request.");
    return;
  }

  // Chạy thử ở máy: DRY_RUN=1 chỉ in thứ tự ứng viên, không request ai.
  if (process.env.DRY_RUN) {
    console.log(
      `[DRY_RUN] Thứ tự ứng viên: ${candidates.map((c) => `${c} (${load.get(c) ?? 0})`).join(", ")}`,
    );
    return;
  }

  // Thử lần lượt: người không phải collaborator sẽ bị GitHub từ chối, khi đó chọn người kế tiếp.
  for (const login of candidates) {
    try {
      gh([
        "api",
        "-X",
        "POST",
        `repos/${REPO}/pulls/${PR_NUMBER}/requested_reviewers`,
        "-f",
        `reviewers[]=${login}`,
      ]);
      console.log(`Đã request review từ ${login} (đang chờ ${load.get(login) ?? 0} review khác).`);
      return;
    } catch (error) {
      console.log(`Không request được ${login}: ${String(error.stderr ?? error.message).trim()}`);
    }
  }
  console.error("Không request được ai trong .github/reviewers.txt.");
  process.exit(1);
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? "").href) {
  main();
}
