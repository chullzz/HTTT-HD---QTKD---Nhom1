import assert from "node:assert/strict";
import { test } from "node:test";
import { parseMembers, rankCandidates, skipReason } from "./auto-assign-reviewer.mjs";

test("parseMembers bỏ dòng trống, chú thích và khoảng trắng", () => {
  assert.deepEqual(parseMembers("# nhóm\nalice\n\n  bob  # trưởng nhóm\r\ncarol\n"), [
    "alice",
    "bob",
    "carol",
  ]);
});

test("rankCandidates xếp người ít review đang chờ nhất lên đầu", () => {
  const ranked = rankCandidates({
    members: ["alice", "bob", "carol"],
    author: "dave",
    load: new Map([
      ["alice", 3],
      ["bob", 0],
      ["carol", 1],
    ]),
  });
  assert.deepEqual(ranked, ["bob", "carol", "alice"]);
});

test("rankCandidates không chọn chủ PR, không phân biệt hoa thường, bỏ trùng", () => {
  const ranked = rankCandidates({
    members: ["Alice", "bob", "ALICE", "carol"],
    author: "alice",
    load: new Map(),
  });
  assert.deepEqual(ranked.sort(), ["bob", "carol"]);
});

test("rankCandidates tính load không phân biệt hoa thường", () => {
  const ranked = rankCandidates({
    members: ["Bob", "carol"],
    author: "x",
    load: new Map([["bob", 2]]),
  });
  assert.deepEqual(ranked, ["carol", "Bob"]);
});

test("rankCandidates chọn ngẫu nhiên khi hoà", () => {
  const members = ["a", "b", "c"];
  const low = rankCandidates({ members, author: "x", load: new Map(), random: () => 0.5 });
  const seq = [0.9, 0.1, 0.5];
  const shuffled = rankCandidates({
    members,
    author: "x",
    load: new Map(),
    random: () => seq.shift(),
  });
  assert.deepEqual(shuffled, ["b", "c", "a"]);
  assert.equal(low.length, 3);
});

test("rankCandidates trả mảng rỗng khi chỉ có chủ PR trong danh sách", () => {
  assert.deepEqual(rankCandidates({ members: ["alice"], author: "alice", load: new Map() }), []);
});

const basePr = {
  state: "open",
  draft: false,
  user: { login: "alice", type: "User" },
  requested_reviewers: [],
  requested_teams: [],
};

test("skipReason: PR Ready chưa ai review thì cần gán", () => {
  assert.equal(skipReason({ pr: basePr, reviews: [] }), null);
});

test("skipReason: bỏ qua PR Draft, đã đóng, của bot", () => {
  assert.match(skipReason({ pr: { ...basePr, draft: true }, reviews: [] }), /Draft/);
  assert.match(skipReason({ pr: { ...basePr, state: "closed" }, reviews: [] }), /đóng/);
  const bot = { ...basePr, user: { login: "dependabot[bot]", type: "Bot" } };
  assert.match(skipReason({ pr: bot, reviews: [] }), /bot/);
});

test("skipReason: bỏ qua PR đã có reviewer hoặc đã có người review", () => {
  const withReviewer = { ...basePr, requested_reviewers: [{ login: "bob" }] };
  assert.match(skipReason({ pr: withReviewer, reviews: [] }), /reviewer/);
  const withTeam = { ...basePr, requested_teams: [{ slug: "t" }] };
  assert.match(skipReason({ pr: withTeam, reviews: [] }), /reviewer/);
  assert.match(skipReason({ pr: basePr, reviews: [{ user: { login: "bob" } }] }), /review/);
});

test("skipReason: review của chính chủ PR (trả lời comment) không tính", () => {
  assert.equal(skipReason({ pr: basePr, reviews: [{ user: { login: "alice" } }] }), null);
});
