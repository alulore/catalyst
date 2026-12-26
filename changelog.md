# catalyst changelog

## 99.0.0 — 2026-12-26
### Trial
Trial of the release workflow.
+ nothing

## 0.10.0 — 2026-12-26
### Calls with named values
Generated calls take one object with named values, so you pass only what you need. Existing calls need updating after you regenerate; the README shows how.
+ client.get.pets({ limit: 20 }) replaces client.get.pets(undefined, undefined, 20); path values, query values, body, headers and signal all go by name
+ catalyst api diff reports PARAMETER_RENAMED when a value gets another name in the call
~ Old calls that pass values are type errors, so the compiler lists what to update
~ Reordering parameters in a spec no longer breaks callers, so api diff has no PARAMETER_MOVED any more
~ Parameters named after a reserved word lose their underscore: _class is class

## 0.9.1 — 2026-12-26
### The agent skill on Linux
Installing Catalyst with toolkit on Linux now gives your agents the catalyst skill, as it does on Windows.
! The Linux packages include the skill folder

## 0.9.0 — 2026-12-26
### Typed API errors
Your editor now knows the fields of the errors an API describes. Regenerating a client can rename methods and types.
+ A failed call has a typed error.body for the JSON errors the spec describes; checking error.status narrows it
+ catalyst api show lists the described errors, and catalyst api diff reports changes to them
~ error.status is always the HTTP status, also when the response body has a status of its own
~ Acronyms, single letters and dots now split into words in generated names: httpstatus is httpStatus, GetAuserResponse is GetAUserResponse
~ Built with Auxil 0.6.1

## 0.8.0 — 2026-12-18
### Linux builds for CI
Catalyst runs on Linux again, so CI can check generated clients on x64 and ARM64 runners.
+ Linux x64 and ARM64 builds at downloads.alulore.com: one self-contained file each, with no .NET runtime to install
+ Every published version stays available, so CI can download the one that generated a client
~ Binaries are no longer attached to GitHub releases

## 0.7.1 — 2026-11-22
### Rebuilt on .NET 11
The same commands and output, rebuilt on .NET 11 under stricter checks.
~ Built with .NET 11 and Auxil 0.3.0
~ Passes agentfile's analyzers with no suppressions beyond the opt-in `--insecure` certificate bypass; commands, options, output and MCP tools are unchanged

## 0.7.0 — 2026-11-21
### Native build, installed through toolkit
Catalyst is now a native Windows executable that installs and upgrades through toolkit.
+ Native AOT build: a much smaller download and about twice as fast to start
+ Installs with toolkit install catalyst, or irm https://downloads.alulore.com/tools/catalyst.ps1 | iex
+ The MCP server and the catalyst skill are registered automatically for OpenCode, Claude Code and Codex
~ Windows only: the Linux and macOS binaries are gone
~ The catalyst-cli .NET tool package is no longer published; install through toolkit instead

## 0.6.1 — 2026-10-22
### Upper-case HTTP methods
Generated clients now send the HTTP method in upper case.
! Generated TypeScript requests emit upper-case HTTP methods

## 0.6.0 — 2026-10-19
### Agents and API lookups
Catalyst can now answer questions about an API, compare specs, and serve agents over MCP.
+ catalyst mcp runs an MCP server with list_clients, list_operations, show_operation, show_type, diff_spec and generate_clients
+ catalyst api list, show and schema look up operations and types in the names of the generated client
+ catalyst api diff reports breaking and non-breaking changes against an old spec
+ --check compares generated code with the files on disk, and --json prints one JSON document for any command
~ Generated method names are always camelCase
~ Unknown options and stray arguments are usage errors that exit with code 2
~ Content types, YAML specs and the TypeScript generator handle more real-world specs
! Escape codes no longer leak into parsed output lines on CI

## 0.5.0 — 2026-10-12
### Every configured client in one run
Catalyst now generates all the clients a repository declares.
+ catalyst gen openapi without --source generates every client in catalyst.config.json
