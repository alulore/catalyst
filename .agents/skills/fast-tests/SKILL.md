---
name: fast-tests
description: >
  How to run and set up tests so they stay fast without losing correctness:
  targeted runs while building and one full run at the end, a template
  database cloned per test file, parallel test files, and Playwright workers
  on isolated ports and databases. Use when running tests, when setting up a
  project's tests, or when a suite has become slow.
---

# Fast tests

A suite that takes 25 minutes gets run less, skipped, or run three times for
one change. Keep the suite fast by design, not by checking less.

## Running tests while you work

- While building and on fix rounds, run only the tests that cover your change:
  the test files you added or changed and the files for the code you changed,
  by path (`bun test <files>`). Also run typecheck and lint.
- Run the full suite once, on the final diff. A failure means: fix, rerun
  the targeted tests, then run the full suite again.
- Run the full suite earlier when the change touches what many tests share:
  migrations or schema, test helpers or setup, shared config, dependency
  versions.
- Don't run the same full suite twice on an unchanged diff. One green run is
  the evidence: name it in your report.
- Run a suite that takes minutes in the background from the main session, which
  is woken when it ends. A subagent leaves it for the main session to run.

## Database tests: a template, cloned per test file

Replaying every migration for each test file is often most of a suite's time.
With Postgres, build the schema once and give each file its own copy.

1. **Template.** Name it after a hash of everything that shapes the schema:
   the migrations folder, the role setup, the migration runner and the reset
   helper (for example `<app>_test_tpl_<12 hex>`). When the hash changes, a
   new template is built. Old ones are not used again.
2. **Build it safely.** Check whether the template exists without a lock first.
   If it doesn't, take an advisory lock, check again, migrate into
   `<template>_build`, rename it to the template, then
   `ALTER DATABASE … IS_TEMPLATE true ALLOW_CONNECTIONS false`. A half-built
   template is then never visible. Take the lock only for this build; a lock
   held for every reset makes every test session wait in one line.
3. **Clone per file.** The test preload picks a clone name
   (`<app>_test_f_<time>_<random>`), sets the test database URL to it and
   registers an `afterAll` that drops it `WITH (FORCE)`. Close every pool the
   file opened before the drop, including pools helpers open on first use
   (register them, and end them in that same `afterAll`). A forced drop cuts
   off idle connections. In a parallel worker, the error from that cut-off
   connection surfaces as an unhandled error in the next file. Create the clone
   with `CREATE DATABASE <clone> TEMPLATE <template>` the first time a test
   resets the database. That first reset then does nothing more: the clone
   is already fresh.
4. **Repeat what a clone doesn't copy.** Database-level settings
   (`ALTER DATABASE … SET`) and database grants are not copied. Apply them to
   each clone. Roles are cluster-wide, so they come from the template build.
5. **Clean up.** Under the build lock, drop clones older than a few hours, left
   by killed runs. Keep the guard that refuses a test database whose name
   lacks the test prefix.
6. **Turn off fsync on a throwaway CI database.** Every `DROP DATABASE` forces
   a checkpoint. On a CI runner's disk a large one can take seconds, and every
   commit in every worker waits behind it: tests that take 100 ms time out.
   Before the tests run, set `fsync`, `full_page_writes` and
   `synchronous_commit` to `off` with `ALTER SYSTEM`, then
   `SELECT pg_reload_conf()` (for a service container:
   `docker exec ${{ job.services.postgres.id }} psql …`). Never do this on a
   database whose data matters.
7. **Keep the slow path where it means something.** Tests of migration history
   or of a specific migrations folder still reset and replay the real
   migrations.

Then check that each test file stands on its own:

- **Resets.** A file that uses the database must reset it first (in
  `beforeAll`), not rely on a file that ran before it.
- **Server-wide queries.** Filter queries on `pg_locks` or
  `pg_stat_activity` to the current database
  (`database = (SELECT oid FROM pg_database WHERE datname = current_database())`,
  or join `pg_stat_activity` on `datname = current_database()`); otherwise
  they count other files' locks.
- **Fixed names.** Nothing may share a fixed port, temp path or bucket
  between files.

For an in-process database (PGlite, SQLite), run each file in its own process
and make the runner parallel instead.

## Parallel test files

- **Bun.** Use `bun test --parallel=N`. Each file runs in a worker process
  with its own preload run, module state and `process.env`. Files in one
  worker run one after another, so a preload that sets the database URL per
  file is safe.
- **Custom runner** (one process per file). Use a bounded pool. Start the
  slowest files first, using a timings file the runner keeps (gitignored).
  Buffer each file's output and print it in one block. Allow an override
  with `--jobs=N` or a `TEST_JOBS` variable, and end with the slowest and the
  failed files.
- **Choosing N.** Pick it conservatively: about a quarter of the CPU threads,
  or 4. More files at once on a busy machine bring tests close to their
  timeouts. Never raise a timeout to get green; find what is slow.
- **Heavy files.** A file that is heavy on purpose (it transcodes video, or
  inserts 100000 rows) gets slower when other files share the CPU, and can
  reach its timeout. Run it in a serial pass after the parallel one instead:
  `bun test --parallel=4 --path-ignore-patterns='**/heavy-*' && bun test heavy-`.
  Do this only for files that are slow on main too. A test that takes
  100 ms on main and hangs in parallel has a cause to find.
- **Before and after.** Measure the old and the new wall time on the same
  machine, and report both.

## Playwright end-to-end tests

- **Workers.** Set `workers: process.env.CI ? 2 : 4` and keep
  `fullyParallel: false`, so tests inside a file stay in order.
- **Ports.** Pick free ports once, in the config's main process: listen on
  port 0, read the port, close. Write them to `process.env` unless already
  set. Workers re-read the config and inherit the env, so they agree, and an
  explicit env override still wins. Build `baseURL` and `webServer.url`
  from these ports, never from `localhost:3000`.
- **Database.** Give each run its own database (`<app>_test_e2e_<random hex>`)
  in the same way. Drop it in a teardown project (`teardown: "cleanup"` on
  the main project). That needs no default export, which `globalTeardown`
  does. A run killed with Ctrl-C leaves its database: say how to drop it.
- **Shared state.** Specs that change state every test sees (the app clock,
  global settings or switches, legal-text versions, owner accounts, global
  counts on a dashboard) go in their own projects. Chain them with
  `dependencies` so they run after the parallel project, one at a time. Name
  them in the config, and say in the project docs that a new spec of this
  kind must join that list. `mode: "serial"` orders tests only within a
  file, so it doesn't help here.
- **Hydration races.** Parallel load exposes them: a server-rendered button
  that is clickable before the page hydrates and does nothing when clicked.
  Fix the product (keep the control disabled until hydrated), not the test.

## Flakes that parallel runs expose

A test that fails only under parallel load is a bug in the test or the code.
Common causes:

- **Clock-relative stamps.** A row stamped with the app clock, then a test
  that resets the clock to the same instant. Create such rows before moving
  the clock, or move the clock forward only.
- **Server-wide counts.** Locks, sessions or rows counted across every
  database or every test's data. Scope them to the current database or to
  the test's own records.
- **Wall-clock assertions.** For example "re-arms in more than 2 seconds",
  measured after work whose length depends on load. Assert against an
  injected clock, or against values the code computed, instead.
- **Requests merged into one already in flight.** Wait for in-flight reads to
  settle before triggering the event the test expects to cause a new one.

Rerun only to diagnose: run the one file many times, several at once, to
reproduce the failure, then read it. Report a cause you couldn't find, with
the evidence.
