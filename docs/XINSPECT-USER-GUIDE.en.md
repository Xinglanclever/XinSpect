# XinSpect User Guide: Operations, Diagnostics and Evidence

Revised 2026-11-30 for v3.36. Download assets for historical versions remain unchanged.

Advancements: We Need to Go Deeper.

This is the new operational handbook. It starts with tasks, controls and interpretation, then leads to the existing technical encyclopedia. Guide identifiers begin with U so original book 0 through book 15 and appendix bookmarks remain valid. The reference encyclopedia retains its original Chinese text and historical context.

## Part U0 From first launch to a defensible result

### U0.1 Choose an entry point and a task

The desktop application provides graphical tools and continuous monitoring. The CLI provides commands and automation entry points. The TUI adds selection, usage previews and result reading within the same terminal session. TUI is in beta; feature completeness and a fully polished experience are not guaranteed.

These interfaces share services where implemented; they do not promise identical capabilities on every page. A desktop page listed by pages is not automatically an executable terminal operation. Use help for commands and pages for the actual page-to-CLI mapping.

For an initial inspection, keep the default settings. For missing fans, start with U4. For identity and driver questions, run status. Reading documentation does not require enabling advanced diagnostics.

### U0.2 Your first terminal session

Run the executable from PowerShell or Windows Terminal. The first example belongs in the external shell. The remaining commands belong at the XinSpect prompt. Do not copy prompt characters as part of a command.

```powershell
.\XinSpectConsole.exe
```

```text
ver
status
help
book U0
sys
fan
```

ver identifies the running application. status queries the current process and WinRing0 service. sys samples live sensors; fan lists exposed tachometer channels. These answer different questions. Run facts when you need a reusable hardware snapshot.

### U0.3 A five-minute collection workflow

Record the time, current workload and application version before collecting. Then collect once, inspect availability, and narrow to a domain or exact key.

```text
facts
health
domain cpu
domain nvme
fact msr.ia32_therm_status
```

The health distribution helps locate missing evidence; it is not a certification that the computer is healthy. Summary tables may shorten values. Follow their hints and query an exact fact key when you need more detail.

Use refresh or facts --refresh after a configuration change or when the snapshot is stale. Repainting the screen is not a new collection.

### U0.4 Three reading paths

New users: U0, U1, U3, U4. Learn the controls, then distinguish missing data, insufficient privilege and unsupported hardware.

Troubleshooting: U2, U4, U5, U8. Change one condition at a time and retain before-and-after evidence. Elevation, restarts and configuration changes can otherwise destroy the comparison baseline.

Automation and maintenance: U7, U9, U10, U11. Understand formats, exit codes, sensitive data and version binding before exploring the technical dictionary. Use book reference for the retained encyclopedia.

### U0.5 Examples, implementation and evidence

Examples illustrate syntax. They do not assert successful execution on every device. A service status is Windows' report at the query time. A channel count is what the backend exposes, not an expected physical fan count.

Implemented means a code path exists. Unit-tested means specified inputs were exercised. Hardware-tested means a recorded configuration was actually used. None of these automatically establishes support for other platforms. Missing evidence must remain visible.

The new guide has a Traditional Chinese source, shared Simplified Chinese presentation and a separate English edition. The older technical reference remains Chinese; its entry point explicitly says so.

## Part U1 One session, two terminal interfaces

### U1.1 Entering, leaving and returning

Type tui to open the menu, or press F2 at an empty CLI prompt. Type cli or press F2 in the TUI to return. Esc at the main menu returns to CLI; Esc on a result page follows its parent. exit ends the application.

Both presentations share the executor, facts cache, command history, language and safety settings. Changing presentation does not itself require another hardware collection. Elevation starts a new process, so do not assume the old in-memory snapshot survives it.

### U1.2 Reading the menu

Wide terminals show categories, commands and a usage preview side by side. Narrow terminals place the preview below the command list. Arrows select. Enter runs a command without mandatory input, or opens the command line with required arguments ready to complete.

The header reports mode, version, identity and driver summary, followed by diagnostic settings, cache and history. The bottom retains the command prompt and key hints. If width clips a status summary, run status for the full report. Meaning is conveyed in text as well as color.

### U1.3 A command line on every page

Start typing on a menu, help page, book page or ordinary result page to enter a command at the bottom. Tab or a colon also opens input. You can type help fan without returning to the main menu, or run fan directly while reading its chapter.

Execution still uses the shared validation and safety checks. The TUI does not bypass required arguments, permission failures or consent. Selecting an operation that needs input prepares the command; it does not invent arguments and run it.

### U1.4 Completion, editing and history

Tab cycles completion candidates; Shift+Tab cycles backwards. Supported candidates include command heads, help commands, book identifiers, page keys, languages and the existing safety settings. This is not a general shell parser or a promise of filesystem path completion.

Left and Right move the input cursor. Home and End move to its boundaries. Backspace and Delete remove text; Ctrl+U clears it. Up and Down browse history while editing, but select or scroll while reading. Check the bottom hints to identify the current focus.

### U1.5 Search, categories and recent commands

Press slash or F3 at the main menu to search the command catalog. Left and Right change category. F4 shows recent commands. Clear an overly narrow category or search before concluding a command is missing.

Menu search finds operations. fact searches collected keys and values. book search searches documentation. keys searches the static catalog of possible facts, which does not guarantee production on this computer.

### U1.6 Results, help and book navigation

Help and book directories have selectable entries: use Up, Down and Enter. Body text supports arrows, Page Up, Page Down, Home and End. Book sections provide Left and Right for adjacent sections. Esc follows the parent, F1 opens command help, and F2 returns to CLI.

Live commands such as dash and top use their own terminal interaction. After they finish, the TUI returns to its result or menu flow. Cursor-control sequences are presentation instructions and must not be replayed as report text.

### U1.7 Language, size and Legacy

Each CLI launch defaults to Traditional Chinese, regardless of the saved desktop language. Specify --lang zh-T|zh-S|en at startup to override it. Use lang zh-T, lang zh-S or lang en during a session. F6 cycles Traditional Chinese → Simplified Chinese → English → Traditional Chinese while browsing the TUI or at an empty CLI prompt. Switching between CLI and TUI retains the session language. Presentation language must not rewrite formal fact keys, SIDs, hardware model names or machine-format fields.

The normal build uses ANSI and terminal control. The plain-text Legacy build is useful when traditional consoles display escape codes or broken graphics. Resizing changes layout; use scrolling and exact-key queries to inspect long results rather than assuming a wider window reveals every stored field.

### U1.8 One-shot commands and redirected input

From PowerShell you may run .\XinSpectConsole.exe status, .\XinSpectConsole.exe fan or .\XinSpectConsole.exe --lang en help. Redirected multiline input uses batch line processing and has no interactive key events.

The full-screen TUI requires an interactive terminal. Do not redirect it to a text file as if it were a report exporter. Interactive help and one-shot --help describe different entry points; removing dashes from an option does not necessarily produce a valid session command.

## Part U2 Identity, permissions and WinRing0

### U2.1 The complete status report

Inside XinSpect, status, permissions, whoami and ring0 display the same read-only report. The whoami alias is not a complete emulation of the external Windows command and its switches.

The report includes process account type, TokenElevation, TokenGroups SIDs and attributes, and WinRing0 service state from SCM. Header queries are briefly cached to keep key handling responsive. Running status explicitly refreshes the data.

### U2.2 Account names, Administrators and elevation

An account named Administrator does not establish effective access for this process. XinSpect uses SIDs and the current process token. Administrators is a group; Administrator is the concise label used when that group is effective in this token.

A filtered token containing the group is marked accordingly. The detailed table preserves deny-only or disabled attributes. Elevation is queried separately. No one field proves every hardware operation will succeed.

### U2.3 SYSTEM and built-in service accounts

SYSTEM, LOCAL SERVICE and NETWORK SERVICE are classified by TokenUser SID rather than translated account names. NETWORK SERVICE includes its final E. Virtual service accounts and IIS application pools receive separate account-type labels.

These are identities, not steps on a universal privilege ladder. Service isolation, restricted tokens, integrity, resource ACLs, individual privileges and device policy can affect an operation independently. SYSTEM does not imply a driver is installed or usable.

### U2.4 Backup Operators, Power Users, Users and Guests

The token may contain several groups at once. The report retains them rather than forcing a single class. Known groups use stable English names with SIDs; unknown entries retain their SIDs.

Backup Operators membership does not establish that a backup privilege is enabled. Power Users does not automatically mean Administrators. Users and Guests remain subject to policy and resource access checks. Read the state column, not just the name.

### U2.5 Enabled, disabled and deny-only

Enabled groups may participate in access grants. Disabled groups do not provide the same effect. A deny-only group participates in deny checks and cannot grant an allow access right. Filtered administrator tokens are a common reason to distinguish these states.

This is a view of the process token, not an exhaustive directory lookup of the account's memberships everywhere. A group missing from this list is not proof that the account can never belong to it. Query failures remain unknown rather than being labeled not elevated.

### U2.6 Registration, running state and device access

Not registered means known names were absent and name enumeration succeeded. Registered/stopped means the service exists but SCM reports it stopped. Registered/running means SCM reports Running. Transitions and failures are shown separately.

None of these proves that a device handle can be opened, an MSR read succeeded, or every PCI and SMBus path is supported. The details preserve the actual service name and ImagePath. XsRegProbe or PawnIO must not be mistaken for a registered WinRing0 service.

status does not start a service to manufacture a favorable status. Backend readiness and actual read results have their own scope and evidence.

### U2.7 When elevation helps

If an operation explicitly reports InsufficientPrivilege and you are authorized to administer the machine, consider elevate. Approval starts an elevated process; cancellation leaves the current session available. Documentation and existing-snapshot filtering do not need elevation merely to work.

Elevation cannot add support for a controller, repair every service path, remove a driver block or create a tachometer wire on a splitter. Save the original error and change only the privilege condition when comparing results.

### U2.8 Driver troubleshooting boundaries

--repair-ring0 is an explicit service repair operation, unlike the read-only ring0 alias. Its existing workflow handles a stale driver-service path and changes registration. Do not run it merely to inspect status.

Retain Code Integrity and other original diagnostics for signing, HVCI or vulnerable-driver blocks. Disabling Windows protection is not a general troubleshooting instruction in this guide. Ask which backend can provide which capability rather than declaring one universal driver-ready state.

## Part U3 Interpret facts before interpreting numbers

### U3.1 The six availability states

Present means a usable result exists. Unknown means a candidate or description is not confirmed. NotApplicable means the item does not apply to this machine. NotSupported means the platform or this version lacks the path. InsufficientPrivilege identifies a privilege failure. ReadError means an attempted read failed without justifying that specific diagnosis.

Unknown and ReadError are not zero. NotApplicable is not a failure. Keep availability and UnavailableReason when reading details; one gray dash cannot preserve these distinctions.

### U3.2 Trust labels are a separate axis

Reported describes a source's statement, such as WMI or firmware. Derived describes a calculation. Measured describes acquisition by a stated method and still requires an error model. Speculative is inference and must not become direct-measurement or compliance-pass evidence.

Availability and trust are separate. Extra decimal places, several agreeing applications or a favorable label do not independently establish accuracy. Applications may share the same underlying provider.

### U3.3 facts, keys, fact and domain

keys lists the static catalog. facts collects a session snapshot. fact searches cached keys and values. domain filters by formal prefix. Dynamic device facts do not necessarily fit a static-key count, and catalog size is not the count of successful reads.

Try keys nvme to learn names, then facts and domain nvme. Query the exact key for detail. Observe displayed row limits and truncation notices instead of assuming a summary contains everything.

### U3.4 Collection time and source time

A snapshot timestamp, a provider update timestamp and a UI redraw are different events. A changing screen does not prove every field is newly measured. Unknown source freshness must remain unknown.

After facts, a workload change may appear in sys while domain still shows the earlier snapshot. Refresh before a controlled comparison and retain source, scope and workload conditions.

### U3.5 Reading cross-checks

A cross-check compares statements. First verify that they describe the same device, quantity, units and time window. CPU package power and wall-socket power cannot be treated as contradictory readings of the same quantity.

Agreement does not prove independence. Missing evidence should be unverifiable, not silently consistent. Retain both statements and their limitations when they disagree.

### U3.6 Capability and current state

SPD JEDEC profiles, maximum PCIe links and instruction-set support describe capability. Current memory settings, negotiated links and temperatures describe other states and times. Similar names do not make values interchangeable.

A nominal SPD profile must not fill a missing controller timing. ECC capability must not become ECC enabled. Distinguish support, activation and actual error-event evidence.

## Part U4 Complete fan inventory and missing-channel diagnosis

### U4.1 Why the old output could show two rows

The old CLI dropped zero-RPM and unavailable channels, visited only one subhardware level, and shortened combined names at the end. It could therefore omit exposed channels and hide the Fan #1 or Fan #2 suffix that distinguishes them.

The new reader recursively visits the hardware tree and keeps the full sensor name and device path. It reports tachometer channels rather than claiming to count physical fans in the chassis.

### U4.2 Reading the fan table

fan separates Sensor, Speed and Device path. A positive RPM is the sample reported during this pass. Zero is a reported zero, possibly a stopped mode or another condition. Unavailable means there is no usable sample; it is not rewritten as zero.

The summary counts positive, zero and unavailable channels separately. A device update error does not discard successful devices. Failed devices' old cached values do not masquerade as fresh samples. Partial errors remain visible.

### U4.3 One motherboard name can have several channels

A motherboard, its Super I/O controller and each tachometer are different levels. Several rows may share a device path but have different sensor names or identifiers. Conversely, the same stable backend identifier must not be counted twice.

Keep the whole output, not just the first part of a shortened name. Use the TUI result pager for wrapped rows. A clipped ASUS model name does not identify which connector is absent.

### U4.4 Fans, pumps, splitters and hubs

Several physical fans may share a motherboard header while only one tachometer wire returns a signal. Software then sees one RPM channel. Some pumps appear as fan-speed sensors; some USB controllers require explicit backend support before any channel is exposed.

A control percentage is not RPM. PWM channel count is not physical fan count. A graphics card with two fans does not necessarily expose two independent speed readings. Inspect wiring and controller capabilities before concluding enumeration is wrong.

### U4.5 A missing-fan workflow

First run status and retain identity plus WinRing0 registration/running state. Then run fan and retain full names, zeros, unavailable values and errors. Next inspect the same controller in the desktop sensor page.

If GUI shows more than CLI, record both versions, startup times, elevation and exact sensor paths. If both lack a channel, compare BIOS or vendor-controller readings; they may use different access paths. Do not automatically attribute every difference to display truncation.

Identify which applications control fans and which only observe. Several writers fighting over a controller can invalidate the comparison. This is a diagnostic distinction, not permission to terminate the user's applications.

### U4.6 Reading speed versus controlling speed

fan does not set a curve, switch manual control or force a duty cycle. The GUI fan controller is a separate hardware-write workflow with its own supported controls, RPM mapping, gates and restoration behavior.

Do not use stopping a fan as a generic missing-data test. CPU cooling, VRM cooling, pumps and chassis airflow can all be affected. Identify the channel with read-only evidence before considering a hardware-specific control procedure.

### U4.7 A useful fan issue report

Include version and normal/Legacy build, motherboard and controller models, expected connector names, status output, the complete fan table and errors, GUI/BIOS comparisons, and splitter or USB-hub wiring.

Redact personal account names, paths and serial numbers as appropriate. Preserve sensor names, controller models, versions and error codes. An expected count alone does not distinguish physical fans, controllable outputs and readable tachometers.

## Part U5 Hardware workflows and boundaries

### U5.1 Processor topology and clocks

Start with the CPU page or domain cpu, then inspect relevant MSR evidence. Cores, threads, processor groups, packages and sockets are different scopes. Multi-socket and heterogeneous-core systems require particular care.

sys is not a complete per-core analysis. A decoded ratio, an operating-system aggregate and a sampled effective frequency may have different definitions. Understand the method before using a peak as sustained-performance evidence.

### U5.2 Memory, SPD and ECC

page memory, domain queries and ecc provide different projections. Read module capacity, ranks, channels, SPD ratings and controller configuration separately. One module's rate must not become the unique current value for a mixed configuration.

WMI ConfiguredClockSpeed is reported configuration, not a direct oscillator measurement. Missing current controller timings stay unknown. Distinguish ECC capability, enabled state and WHEA memory-error evidence.

### U5.3 GPU, power and display links

GPU temperature, hotspot, memory temperature, utilization and power may not all be exposed. VRAM usage and a process working set describe different quantities. Retain adapter identity and source, especially with several GPUs.

sys, top and dash are summaries. Detailed display-link, gamut and GPU operations belong to their desktop pages where implemented. Do not replace unavailable VRAM with system RAM or silently classify shared memory as onboard VRAM.

### U5.4 Storage, SMART and surface reading

storage queries related facts; health summarizes availability. surface C: all explicitly requests the fixed-volume read scan. It consumes I/O and can compete with actual work. Use help surface for its bounds and block-size syntax.

NVMe and ATA use different protocols. Do not force ATA SMART requests into an NVMe path to fill a table. A caller timeout does not prove a non-cancellable kernel request ended. An error-free bounded scan is not a guarantee about the entire drive.

### U5.5 USB and PCIe

usb lists ports, pcie describes negotiated links, and pci scan plus pci dump provide lower-level configuration evidence. Identify the device in a higher-level view before investigating registers.

A link below maximum capability can reflect power management, wiring, lane sharing, an adapter or real negotiation. Preserve BDF, load conditions and before-and-after samples. Do not confuse bus ranges, segments and device indexes.

### U5.6 Network, security and firmware

net, security and firmware summarize different domains. posture has its own live acquisition path, so it may legitimately differ from an earlier facts snapshot. Compliance additionally depends on sufficient rule inputs.

A firewall rule, an offload capability and an actual packet path are different evidence. A firmware version does not prove independent verification of its contents. Unimplemented probes and default constants must not become measurements merely because a label looks authoritative.

### U5.7 Power, batteries, history and events

power and battery provide related but distinct data. NotApplicable for an absent desktop battery is normal. Design capacity, full-charge capacity and current charge have different meanings and units.

history reads existing persisted samples; it cannot reconstruct time when logging was off. bsod lists minidump evidence. No files does not prove no crashes ever occurred: configuration, cleanup and access can affect availability.

### U5.8 MSR, EC, ME and chipset

msr requires an available kernel route. One readable index does not establish support or safety for every other index. ec, me and chipset expose their implemented evidence, not unrestricted raw-write access.

Reads can have side effects. EC transactions, read-to-clear registers and firmware ownership require explicit handling. Unsupported platforms must retain a reason instead of borrowing another platform's bit definitions.

## Part U6 Monitoring, tests and safety settings

### U6.1 Choosing sys, top or dash

sys samples once. top 2 refreshes at the requested interval. dash presents a full-screen trend view. Monitoring observes workload; it is not a hardware stability test.

Use Ctrl+C to stop top and the displayed q/cancel controls to leave dash. In TUI you may return first to a result page. Exiting the terminal window is not equivalent to orderly completion and may lose useful output.

### U6.2 CPU power sources and RAPL

Verified RAPL and an unverified LHM package candidate retain different labels. A failed route must not be filled with an unrelated power sensor. Passive monitoring must not silently start a CPU load to validate power.

Power depends on energy difference over a time window. Warm-up, wrapping counters, units, clocks and measurement scope matter. An unavailable reading remains unavailable. Wall-socket power is not a direct ground truth for the CPU package scope.

### U6.3 The two safety levels

Use safety status to inspect settings. The first level enables advanced diagnostics and related CPU/DRAM testing. The second concerns more dangerous hardware writes or threat tests. Turning off the first must also prevent the second from remaining effective.

A switch does not satisfy every operation's consent requirement or prove platform support. Read the operation's help, target, storage path and restoration procedure before considering it. Enabling everything is not a first-run workflow.

### U6.4 Preparing Deep Bench

Read help deepbench for the current quick/full syntax, targets, storage path and --confirm requirement. Platform and safety gates determine actual execution. Skipped or unsupported items are not successful measurements.

Record power mode, cooling, environment, version and duration. Background-workload conditions matter, but do not terminate user work without permission. A one-off peak on another computer is not an accuracy comparison.

### U6.5 Cancellation, timeouts and partial data

Cancellation may stop future work without immediately cancelling a kernel I/O request. UI return, watchdog expiry and actual completion are different. Do not repeatedly reissue a request to a stuck device.

Preserve completed results and failure reasons, stating that the report is partial. Save diagnostics before configuration changes or restarts. Do not claim cleanup finished while work remains outstanding.

## Part U7 Export, evidence, privacy and automation

### U7.1 Human output and machine formats

Interactive tables may contain colors, wrapping, row limits and explanations. Automation should use formal structured entry points rather than parsing translated labels, borders or shortened values.

Run .\XinSpectConsole.exe --help in the external shell for one-shot options. Session help describes interactive commands. The two are related but not interchangeable namespaces.

### U7.2 Your first evidence JSON

From external PowerShell:

```powershell
.\XinSpectConsole.exe --json evidence --out evidence.json
.\XinSpectConsole.exe --json evidence --query platform. --out platform.json
```

Retain keys, availability, provenance and collection metadata. File creation does not mean every fact is Present. --json evidence may return 2 for unavailable facts; scripts must interpret both the code and the payload rather than treating every nonzero result identically.

### U7.3 Scope and denominators

--query and --only narrow supported exports; consult the current --help for valid combinations. A partial export must retain its scope. Success in a small selection cannot establish full-machine coverage.

Static catalog keys, dynamic devices, successful facts and uncollected items are different denominators. Match scopes before comparing two machines or two snapshots.

### U7.4 Compliance and Merkle

compliance and one-shot --compliance --format sarif project existing facts through rules. Unverifiable is not Pass and does not by itself prove compromise. Preserve the missing input reasons.

merkle fingerprints selected stable facts. It supports comparison or integrity workflows, not truth certification for each input source. Identical hashes can reflect identical limitations. Retain version, scope and original output.

### U7.5 Offline Redfish and Bridge

redfish reads an offline directory; it does not automatically contact a BMC. Check device scope, timestamps and redaction. Ambiguous multi-controller observations must not be collapsed into an invented unique scalar.

ipc exchanges messages with Bridge. Distinguish disconnection, timeout and an error response. A nonresponsive Bridge is not evidence of no threats. IPC does not bypass service permissions or safety consent.

### U7.6 Review data before sharing

Reports can contain serials, UUIDs, account or filesystem information, network identifiers, BMC content and configuration. Inspect the actual file before sharing, not merely what the UI hid. status ImagePath can contain a private path.

Keep diagnostically necessary models, versions, keys, sources, states and error codes. External AI, issue trackers and public reports are separate data destinations. Local processing does not make later sharing local.

### U7.7 A reproducible report

Retain application version, development/release origin, complete command, language, privilege state, backend/service status, collection time, relevant hardware, raw result and exit code. For a regression, identify the last known good and first known bad versions.

Keep test evidence separate from product evidence. Unit tests do not replace hardware runs, and one hardware run does not establish a compatibility matrix.

## Part U8 Diagnose by symptom

### U8.1 Every sensor appears empty

Run ver and status, then inspect sys, fan and facts separately. If WMI facts work while sensors are empty, investigate the sensor backend, access and controller support before blaming the entire collection pipeline.

Retain initialization failures. A missing field is not proof of a damaged motherboard, nor is standard-user access the only possible cause. Driver blocks, stale paths and unsupported hardware have different failure paths.

### U8.2 Administrator but still unable to read

Confirm the current process is elevated rather than relying on an account name. Then inspect WinRing0 registration, running state and the actual read error. Token access alone cannot guarantee device access.

One capability may route through PawnIO while another needs a different backend. Report capability, index and device instead of saying all drivers are broken.

### U8.3 Mixed Chinese or Chinese in English mode

Confirm lang and distinguish product UI from original hardware names or retained reference quotations. The new English guide uses its own source text. The older reference is explicitly identified as Chinese.

For an untranslated control, status, help text or error, provide the exact string, command, language and version. Simplified terminology defects may involve shared conversion or late bindings, not just one static label.

### U8.4 Unselectable pages, missing input or duplicate output

Verify an interactive terminal and the minimum size displayed by the application. Menu selection and body scrolling are different modes. Help/book directories should select with arrows and open with Enter; prose pages should scroll.

Record the transition sequence, such as tui to help to book to fan, width, height, normal/Legacy build, language changes and live commands. This distinguishes focus, pagination, output capture and control-sequence failures.

### U8.5 A single device or field fails

Narrow by device and capability while preserving other successful results. Never use the first device's value to fill every adapter, NUMA node or controller.

Check name, unit, availability and source. Matching motherboard models may still use different firmware. A useful version comparison identifies whether application, driver, BIOS or configuration changed.

### U8.6 Slow startup or cancellation that does not finish

Separate initialization, WMI, hardware I/O, formatting and file writing. A still screen does not prove no progress, and watchdog return does not prove the underlying request stopped. Retain the last visible phase and elapsed time.

Avoid launching repeated collections against the same stuck controller. Preserve command, platform and available diagnostics before restarting. Forced termination does not prove all kernel state was released.

### U8.7 Documentation cannot conceal unresolved probes

The audit still identifies constant or unwired probes, including WoL packet, RTC drift, selected network/firmware summaries and methodology-sample provenance. These require product-code and production-wiring fixes. A rewritten guide does not mark them complete.

Treat fixed zeros and defaults cautiously even if an existing output labels them Measured. Resolution requires concrete source changes and verification evidence, not a larger manual.

## Part U9 Files, updates and deployment

### U9.1 GUI, CLI+TUI, Legacy and deployer

These are different artifacts and entry points. Normal and Legacy terminal builds share command logic but differ in rendering. Choose by operating system, console compatibility and task.

A deployer fetching a file does not prove the application you later opened was updated. Verify the running ver, file version or public checksum against the intended artifact.

### U9.2 Local changes versus public releases

A local build containing this guide and its fixes does not replace binaries attached to an existing GitHub tag. Public inclusion requires checking the actual assets, checksums and release notes.

Do not infer new contents from an unchanged old download URL. Reports should identify origin and development status. Publication claims need concrete remote verification.

### U9.3 Offline book resources

The new guide and retained reference travel with terminal distributions. They do not need a browser. The normal build can embed resources; Legacy also supports the reference as bundled content. Missing documents must produce an explicit failure.

Do not delete adjacent dependencies from a framework-dependent development output and interpret a launch failure as unsupported hardware. Development layouts and single-file distribution packages are different.

### U9.4 Shared settings and language

settings handles sensitive fields for display, but inspect output before sharing. CLI and TUI share session language and risk settings. Explicit language changes are saved to shared settings, but the next CLI launch still defaults to Traditional Chinese unless --lang overrides it. Initializing the CLI default does not rewrite the saved desktop language. Other persisted settings retain their own behavior.

Tests that temporarily change language or configuration should preserve and restore prior values. Validation must not quietly enable dangerous operations or overwrite the user's normal configuration.

### U9.5 Mirrors and regional downloads

Reachability and speed depend on the current network and mirror state. An acceleration link is not a guarantee, and matching filenames do not prove matching bytes. Verify checksums.

For a stale mirror, retain URL, size, time and error. An unavailable Drive mount or unfinished sync must not be reported as a successful mirror update. Public release and mirror publication are separate outcomes.

## Part U10 Maintenance, validation and sources

### U10.1 Production wiring for this revision

Services/ExecutionContextStatus.cs reads process identity and SCM status. XinSpectCli/SessionStatus.cs provides shared presentation, and Program.cs dispatches commands. The status reader does not create services, change tokens or probe MSRs.

Services/FanInventoryReader.cs traverses the hardware tree provided by the CLI LHM wrapper. Regression fixtures replace inputs to the production traversal rather than implementing a second imitation algorithm.

### U10.2 Keeping documentation connected

CommandBook.cs provides interactive command usage. Book.cs loads offline documents and implements section navigation, full-text search and TUI links. This file and its Chinese counterpart are the new main handbook. The old encyclopedia preserves dictionary and history bookmarks.

Operation changes need coordinated help, dispatch, completion and result navigation. Document changes need unique identifiers, matching bilingual section sets, loadable resources, searchable text and valid old bookmarks.

### U10.3 What tests and hardware runs establish

Injected tests cover token classification, group attributes, service states, nested hardware, zero/null RPM, update failures and duplicate identifiers. They do not mean every Windows account type or controller was physically exercised.

Record real token, SCM and fan outputs separately. Synthetic SYSTEM or service-account cases must not be described as actual runs under those accounts.

### U10.4 Useful source locations

For entry points inspect XinSpectCli/Program.cs, CommandBook.cs and InteractiveMenu.cs. For desktop mapping inspect PageRegistry.cs and the relevant Views. For fact semantics use Models and docs/spec/METHODOLOGY.md. For safety boundaries use docs/ENGINEERING-CONSTITUTION.md and each operation's gate.

Trace a formal key through producer, availability, provenance and consumer. A key catalog entry is not proof of acquisition or production wiring.

### U10.5 Primary Windows definitions

Microsoft Learn's Well-known SIDs defines identities and groups. TOKEN_GROUPS and SID_AND_ATTRIBUTES define group attributes; TOKEN_ELEVATION defines elevation information; QueryServiceStatus and SERVICE_STATUS define the queried service state. These specify the APIs, not XinSpect's compatibility coverage.

- https://learn.microsoft.com/windows/win32/secauthz/well-known-sids
- https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-token_groups
- https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-token_elevation
- https://learn.microsoft.com/windows/win32/api/winsvc/nf-winsvc-queryservicestatus

## Part U11 Task index and next evidence

### U11.1 Command families

Presentation and lifecycle: tui, cli, help, book, lang, ver, clear, exit. Identity/settings: status, elevate, settings, safety.

Snapshot queries: facts, refresh, fact, keys, domain, health, pages, page. Hardware domains: battery, storage, net, security, firmware, os, power, ec, me, chipset, ecc.

Live inventories and monitoring: usb, pcie, drivers, posture, bsod, history, sys, fan, top, dash. Deeper operations and evidence: surface, sensor-crosscheck, msr, pci scan, pci dump, ipc, redfish, compliance, merkle, deepbench. Other commands: changelog, mascot. Use help followed by the command for exact syntax and boundaries.

### U11.2 Task recipes

Missing fans: status, fan, book U4.5. Suspected stale facts: refresh, health, then domain with the relevant prefix. Unknown key: keys with a term, then fact with the exact key. Unknown page mapping: pages, then page with its key.

For a confusing number, identify source, scope, units, time and availability before searching the guide. Enabling dangerous settings is not the first diagnostic step.

### U11.3 Finding material with book

book or book guide opens the new guide. book U4 lists fan sections; book U4.5 opens the workflow. book reference opens the original technical encyclopedia. book 6 still opens its data dictionary and appendix identifiers such as F-2 remain valid.

book followed by a keyword searches section titles. book search followed by text searches section bodies. Space-separated terms must all occur in one section. Results report the total and display up to 40 entries; narrow the query when necessary. TUI results are selectable.

### U11.4 When a diagnostic is complete

Be able to identify entry point, version, device, source, time, conditions, the layer that succeeded or failed, and the evidence still missing. A green label or a larger number is not a complete diagnostic.

Keep reproducible evidence and state unresolved limitations. The purpose of the tool is to expose uncertainty and help obtain the next observation, not to fill every table cell.
