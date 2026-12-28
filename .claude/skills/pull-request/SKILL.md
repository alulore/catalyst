---
name: pull-request
description: >
  Use when the user asks to open, create, prepare or submit a pull request, or
  when a branch is ready for review. Covers preflight, self-review, branch
  creation, the title and body, and platform CLI creation for GitHub or GitLab,
  with a manual fallback.
---

# Pull request

Use this when the work is ready for review. Aim for a short, honest PR a
reviewer can read in one pass.

## Preflight

1. Confirm the repo, remote host, default branch and current branch. Stop if
   the remote is missing or unreachable.
2. Read `git status` and the full diff. Stop on unrelated work, secrets,
   generated files or build output.
3. On the default branch, create a `feat/` or `fix/` branch using the repo's
   prefixes.
4. Use the repo's package manager from `packageManager`, the lockfile or the
   scripts. If there is no signal, use `bun` when installed; otherwise ask. Run
   the `check` script or the checks in `AGENTS.md`/README, plus
   `agentfile audit .` when available. Run checks before committing.
5. If dirty, propose a commit message in the repo style and ask before
   committing. Never commit on the default branch. Add the `Verified:` trailer
   when the project's `commitGate` is on.
6. After any approved commit, stop if there is nothing ahead of the default.

## Self-review

Read the full diff. Confirm it matches the request and summary. Run
`git diff --check`. Look for secrets, debug code, commented-out code, generated
files, lockfile noise and unrelated edits. Do not split unless asked; mention
unrelated changes.

## Title and body

Match the repo's title style, for example `feat(auth): add password reset`.

Keep the body brief and plain, the way a person would write it:

- A sentence or two on why the PR exists.
- A short bullet list of the main changes.
- Breaking changes, only if there are any.

Nothing else: no test counts or checks, no screenshots, no long paragraphs, no
links to agent sessions or projects, and nothing saying an agent wrote it. This
replaces any default attribution text; the co-author line in commits stays.

## Create

Show the branch, title, body and checks. Ask before push and PR creation unless
the user already said to create it.

- Use `gh` for GitHub or `glab` for GitLab. If the CLI is missing or
  unauthenticated, print the branch, title, body and compare URL.
- GitHub: `gh pr create --base <default> --head <branch> --title <title>
  --body-file <file>`.
- GitLab: `glab mr create --source-branch <branch> --target-branch <default>
  --title <title> --description <body>`.
- Use a temp body file. Add `--draft` when checks fail or the user asks.
  Return the URL. Do not merge.

If checks pass, create ready. If they fail, create a draft and tell the user
what failed.

## Guardrails

- Never force push, merge or rewrite history.
- Never create a PR from the default branch or include secrets, `.env` files,
  build output or unrelated changes.
- Do not split the PR, or assign reviewers or labels, unless asked.
