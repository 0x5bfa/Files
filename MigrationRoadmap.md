# Migration roadmap

Migrate Files by workflow, beginning with standard-folder browsing. Keep current entry points, behavior and deployment while each workflow acquires a testable ownership boundary. The [audit](ArchitectureAudit.md) identifies existing paths and the [target architecture](TargetArchitecture.md) defines write ownership and dependencies. No implementation phase has started.

## Order of work

```mermaid
flowchart LR
    A["0 · Characterize and capture baseline"] --> B["1 · Browse request lifetime"]
    B --> C["2 · Standard-folder enumeration seam"]
    C --> D["3a · Projection and watcher convergence"]
    D --> E["4 · Logical selection"]
    E --> F["5 · Window and tab ownership"]
    B --> G["3b · Viewport enrichment pilot"]
    A --> H["6a · In-process operation boundary"]
    H --> I["6b · Optional server jobs"]
    C --> J["7 · Boundary enforcement and incremental cleanup"]
    E --> J
    G --> J
    H --> J
```

The browse critical path is **0 → 1 → 2 → 3a → 4 → 5**. Enrichment can proceed on its own view and dispatcher boundary after phase 1 **only** if it leaves the shared collection contract intact. Coordinate modifications to `ShellViewModel` as sequential merges or split the work into distinct files and adapters. Operation policy characterization and phase 6a can proceed alongside browsing. Phase 6b depends on a product requirement for independent job lifetimes and is optional. Phase 7 happens in the PR that removes each bridge. Apply repository-wide enforcement only after a boundary has stabilized.

Every phase can ship with Files' current persisted tab, settings and history formats. Keep routing scoped by feature/entry point. For a migrated request, select the owner once before execution and use the old path for ineligible cases. Keep a bridge only while named callers remain. Never dual-execute file operations and never let two code paths write the same active view state. If a phase needs multiple PRs, merge a seam with its first caller, move additional callers individually and delete the bridge when the last caller moves. Keep PRs small, rebase against active changes in shared classes and avoid renames or formatting changes in those PRs. Record compatibility cases in each PR description.

## Phase 0 — Measure and characterize navigation

| Field | Plan |
| --- | --- |
| Objective and prerequisites | Establish dispatch, enumeration and presentation timing before changing behavior. Requires the current Files revision, reproducible fixtures and a packaged Release x64 build with opt-in diagnostics. No other phase is a prerequisite. |
| Affected surfaces and changes | Trace one path from `BaseLayoutPage.OnNavigatedTo` and `ShellViewModel.RefreshItems` through native/fallback selection, first provider item, first bound update, container realization and completion. Add correlation IDs, monotonic timestamps, batch counts and a cancellation/late-completion marker with an existing logging facility if adequate or a narrowly scoped EventSource if trace correlation needs it. Make the instrumentation usable in a Release baseline build. Use synthetic fixtures and automated/offline analysis where possible. Document expected layout-switch, selection and cancellation behavior. [Navigation entry](src/Files.App/Views/Layouts/BaseLayoutPage.cs#L511) · [Enumeration and publication](src/Files.App/ViewModels/ShellViewModel.cs#L2273) |
| Coexistence and expected benefits | No routing or compatibility layer. Opt-in tracing provides a common clock and joins stages. It makes later performance claims checkable and has no intended performance improvement. |
| Risks and validation | Avoid item-path logging, per-row verbose output and allocations with tracing disabled. Compare trace-on and trace-off runs under equivalent conditions. Validate ordered/reconstructible events, missing/empty folder outcomes and quick A → B → A correlation. Record instrument overhead and one first-row frame correlation with manual visual validation on the baseline runner. |
| Completion, rollback and effort | Merge once the measurement definition, fixture manifest, raw capture procedure and at least the local warm/cold baseline are reproducible, with remaining matrix cases explicitly recorded. Roll back trace helpers and call sites together; no data migration. **Small.** |

## Phase 1 — Own one browse request per pane

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 0, make the standard-folder request awaitable to an internal owner and commit only from the current request. Preserve frame history, normal and special location routing, item sort/grouping, selection timing and unavailable-location presentation. |
| Affected surfaces and changes | `ModernShellPage` and `BaseShellPage.Dispose` own creation/teardown through the existing pane. `BaseLayoutPage.OnNavigatedTo` issues an intent. `ShellViewModel.RefreshItems`, `RapidAddItemsToCollectionAsync`, `CancelLoadAndClearFiles`, completion callback and `ApplyFilesAndFoldersChangesAsync` capture one immutable identity and token. Start with an internal owner in `Files.App`. Publish through the current dispatcher and check identity after each await that can lead to view mutation. Let owned tasks release their resources once finished. [Pane lifetime](src/Files.App/Views/Shells/BaseShellPage.cs#L952) · [Existing request handling](src/Files.App/ViewModels/ShellViewModel.cs#L2273) |
| Coexistence and expected benefits | Keep the existing refresh entry point as a forwarding method where needed. `WorkingDirectory` and the existing list remain the visible contract. No second watcher or global state store. Expected gains are testability and deterministic stale-work rejection. User-visible cancellation and retention are measured separately. |
| Risks and validation | Delayed compare must check identity even for A → B → A, where path equality is insufficient. Test close/split while blocked, same-path refresh, empty/failed target, tab switch, layout switch and UNC timeout. Verify one active request can update status/list/selection and outstanding tasks release native resources after they finish, even when UI has already canceled. Build `Files.App` and run folder interaction scenarios where supported. |
| Completion, rollback and effort | Current-only writes at all pilot apply and completion paths. Preserve callback behavior for accepted requests and retain phase 0 event IDs. Revert the scoped owner wiring and forwarding method together; no saved format changed. **Medium.** |

## Phase 2 — Separate enumeration policy from presentation

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 1, pass metadata batches from the standard-folder listing path through the smallest usable contract. Carry the existing fast-path routing and Files display behavior. |
| Affected surfaces and changes | `ShellViewModel.EnumerateItemsFromStandardFolderAsync` and `EnumFromStorageFolderAsync`, `Win32StorageEnumerator.ListEntries`, `UniversalStorageEnumerator` and `ListedItem` creation. Start in `Files.App` with constructor-provided dependencies and a normal-folder batch contract. Move actual Windows I/O down into `Files.Storage` only once its consumer supplies policy (hidden/protected/dot files, ADS, needed fields). Keep a presentation mapper that creates Files' existing rows and reuses its icon/sort/filter policy. Choose any broader metadata deferred work in a separate PR after phase 0 evidence. [Current fast path](src/Files.App/ViewModels/ShellViewModel.cs#L2488) · [Native loop](src/Files.App/Utils/Storage/Enumerators/Win32StorageEnumerator.cs#L21) |
| Coexistence and expected benefits | Dispatch per location once. Keep library, FTP, archive, search, MTP, Recycle Bin and unsupported paths on established routes until each has equivalence. The pilot can keep existing fallback and icon preload behavior through the owner. This isolates provider fakes. Functional layering itself may add allocations, so measure allocations and first publish on identical inputs. |
| Risks and validation | Preserve path normalization, aliases, case sensitivity, hidden/protected flags, attributes, ADS, cloud placeholders, folder sizes, sort order, Git/tag data, error classification and native handle ownership. Include invalid/inaccessible directories and removable/remote fallback. Compare item keys, visible fields and order with existing behavior, plus build Storage first if changed, then App. |
| Completion, rollback and effort | Provider fake injects success, delay, cancel and named failure cases. No native/UI object leaks across the proposed pure contract for the pilot. One active backend per request and matched real-folder output. Roll back pilot routing or revert the cohort PR and remove unused boundary code. **Medium.** |

## Phase 3a — Isolate collection application and watcher convergence

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 2, define one ordered projection/application boundary and a recovery path for watcher overflow or missed versions. Keep the bulk Reset path deployable. |
| Affected surfaces and changes | `ShellViewModel.ApplyFilesAndFoldersChangesAsync` and `ProcessOperationQueueAsync`, `GroupableBulkConcurrentObservableCollection`, `BaseGroupableLayoutPage` and layout consumers. Use one owner for browse/watcher input. Use generation plus monotonic version where work is queued, and keep a coherent reset for new generation, version gap or unsupported controls. Start with small compatible changes in one ungrouped view only if phase 0 shows meaningful UI cost. Keep stable sort and existing grouping semantics. [Current apply](src/Files.App/ViewModels/ShellViewModel.cs#L1122) · [Watcher queue](src/Files.App/ViewModels/ShellViewModel.cs#L3254) · [Binding collection](src/Files.App/Utils/Storage/Collection/GroupableBulkConcurrentObservableCollection.cs) |
| Coexistence and expected benefits | Legacy controls use a reset from the same projection, while an eligible adapter can apply smaller changes. Preserve displayed item identity when supported. Reduced reset, snapshot or notification cost is a hypothesis. Bound outstanding changes or coalesce with a reset when appropriate. |
| Risks and validation | Check create/delete/rename during enumeration, rename collision, watcher overflow, external operations, rapid filter/sort changes, grouped/column layouts, selection and scroll restoration. Compare final list to a fresh production enumeration and verify no duplicate, stale or wrongly sorted rows. Measure UI stalls, notification counts and memory under churn. |
| Completion, rollback and effort | Every watcher path converges through a current request and all adapters can recover from a missed update. Revert delta application to Reset using the canonical list and revert watcher wiring separately if needed. **Medium to large.** |

## Phase 3b — Pilot viewport-driven enrichment

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 1 and the baseline, isolate one thumbnail or property lane for an existing Details view. Pick the lane only if traces show obsolete work or visible latency. |
| Affected surfaces and changes | `BaseLayoutPage.RefreshItem` and `EnqueueItemLoad`, Details layout, `ShellViewModel.ApplyCachedThumbnailOrPreloadedIconAsync` or `LoadExtendedItemPropertiesAsync` and the relevant existing helpers. Capture visible or realized rows cheaply, coalesce requests, validate item/container/request version before apply and preserve deferred COM entry. Use current `FileThumbnailHelper`/`IconService` and retain existing image/property representations. Change one lane at a time. [Realization](src/Files.App/Views/Layouts/BaseLayoutPage.cs#L1413) · [Current enrichment](src/Files.App/ViewModels/ShellViewModel.cs#L1450) |
| Coexistence and expected benefits | Enable one requester per property or image path for one view. Other layouts, preview and properties panes use current behavior. Expected architectural benefit is explicit work and result lifetime. Potential latency, memory and cancellation improvements require measured results. |
| Risks and validation | Cover fast scroll and recycling, resize and DPI, view switch, long extraction, server disconnect, font files, overlays, cloud/offline, repeated cache hits, key invalidation and dispatcher shutdown. Check cancellation metrics for stale writes and native work completion. Validate current icons/thumbnail eligibility visually and check UI/STA thread traces. |
| Completion, rollback and effort | The pilot meets baseline-derived budgets and preserves fallback behavior. Unwire the pilot request source or revert the pilot PR; no cache or WinMD migration. **Medium** for a lane, **large** for rollout. |

## Phase 4 — Make logical selection pane-owned

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 3a, make selection canonical for the migrated pane so layout resets and watcher changes cannot retarget command execution. Start with ungrouped standard folders. |
| Affected surfaces and changes | `BaseLayoutPage.SelectedItems` and `SetSelectedItemsOnNavigation`, `BaseGroupableLayoutPage.FileList_SelectionChanged`, item manipulation models, `ContentPageContext` and the toolbar. Use a provider-defined identity scoped to the location, mapping existing row objects and rename behavior. A scoped stable path key may be sufficient for the pilot, with tested case/rename semantics. Keep legacy projections of selected rows for actions. Capture selection and target at command invocation. [Selection input](src/Files.App/Views/Layouts/BaseGroupableLayoutPage.cs#L264) · [Selection effects](src/Files.App/Views/Layouts/BaseLayoutPage.cs#L249) |
| Coexistence and expected benefits | Controls and toolbar project pane selection for migrated views. Guard selection synchronization when view items are reset. Legacy views continue to own their selection until switched. Improves ownership, command isolation and testability. |
| Risks and validation | Check keyboard/shift/rectangle selection, focus and rename delay, layout switch, selection after back/up, watcher rename/delete, Select All large lists, tab switching and drag/drop. Ensure status counts, active command context and preview all agree. Record allocation deltas for large selection. |
| Completion, rollback and effort | The pane has one canonical logical selection in the migrated path and the UI keeps action/focus parity. Remove dual mutation paths. Restore previous page ownership for that cohort in a single revert. **Medium.** |

## Phase 5 — Consolidate window, tab and pane ownership

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 4, put durable tab membership and active tab/pane state under the window. Migrate history only after validating frame parity. |
| Affected surfaces and changes | `MainPageViewModel.AppInstances` and session restore, `AppModel.TabStripSelectedIndex`, `BaseTabBar`, `ShellPanesPage`, `NavigationHelpers` and `ModernShellPage`. Move one responsibility per PR, beginning with active tab/pane routing, then create/close/reorder/restore. Keep frame rendering and current serialized tab parameters. If logical history later becomes authoritative, do a separate cutover for back/forward/up and layout history. [Tab restore](src/Files.App/ViewModels/MainPageViewModel.cs#L352) · [Tab activation](src/Files.App/UserControls/TabBar/BaseTabBar.cs#L66) · [Pane activation](src/Files.App/Views/ShellPanesPage.xaml.cs#L196) |
| Coexistence and expected benefits | A read-only legacy projection can preserve existing consumers while the window becomes the writer. Bridge removal follows consumer migration. Fewer globals and explicit disposal should reduce routing errors without promising faster navigation. |
| Risks and validation | Restore mixed tabs with active index, split/column focus, move/reorder/close/reopen/duplicate, multi-window/process activation, back/forward, settings/home/search, external protocol activation and shutdown mid-restore. Include existing saved payloads. Verify app build and manual packaged interaction matrix. |
| Completion, rollback and effort | Migrated topology has a single per-window owner and no second writable tab/index store. Legacy restore payloads round-trip with current releases. Revert one ownership transfer at a time and keep the old serialized format readable. **Large.** |

## Phase 6a — Define an in-process file operation boundary

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 0, characterize copy/move/delete and introduce a typed request/result boundary for one existing route. Depend on phase 4 only for selection integration if that integration changes command capture. |
| Affected surfaces and changes | `PasteItemAction`/`BaseDeleteAction`, `UIFilesystemHelpers`, `FilesystemHelpers`, `ShellFilesystemOperations`/`FilesystemOperations`, `StatusCenterItem` and `StorageHistoryWrapper`. Capture input before awaiting, retain existing execution and decisions, and express completed items, cancellation and partial outcomes where the current path can produce them. UI owns prompting/status presentation; use cases and executors retain explicit actual progress and results. [Current orchestration](src/Files.App/Utils/Storage/Operations/FilesystemHelpers.cs#L230) · [Shell executor](src/Files.App/Utils/Storage/Operations/ShellFilesystemOperations.cs#L46) |
| Coexistence and expected benefits | Adapt the current operation implementation once per request. Leave clipboard/drag-drop, provider transfer fallback or other routes untouched until explicitly migrated. Better testability and accurate command capture justify the boundary. |
| Risks and validation | No duplicate side effects on retry, and no fallback of already committed items. Cover deny/elevation, collisions, recycle vs permanent delete, undo/redo correctness, cross-volume, locked files, provider/clipboard fallbacks, cancellation after partial work and user switching panes or closing. Use temporary fixture directories and compare actual results and history. |
| Completion, rollback and effort | Existing policy, progress, history and side effects match the pilot path. Cross-check per-item results and exact progress terminal state. Revert routing and new contract for that path; completed user work is never replayed during rollback. **Medium to large.** |

## Phase 6b — Optional server-owned job pilot

| Field | Plan |
| --- | --- |
| Objective and prerequisites | After 6a and explicit product need for operation survival or independent Status Center tracking, pick one operation with verifiable reconnect and interruption semantics. |
| Affected surfaces and changes | `Files.App.Server` service/exposure, `Files.App` client adapter, `Package.appxmanifest` and package/MSBuild. If adopted, use explicit typed job submit/query/cancel, an operation ID, server instance/revision, partial result tracking, and a defined client disconnect/restart policy. Keep `ServerAsync` and generated projections and preserve privilege context. Expose completion and job wait as different contracts only when both are supported. [Existing activation](src/Files.App.Server/Program.cs#L21) · [Manifest](src/Files.App/Package.appxmanifest) · [Reference job host](../ReFiles/src/Files.BackgroundServer/OperationHost.cs) |
| Coexistence and expected benefits | Only one owner executes a submitted job. Keep the in-process path for remaining entry points. Unknown submit outcome requires reconciliation by ID and server instance, with no automatic in-process fallback. Potential benefit is independent lifetime. IPC/resident memory costs must be measured. |
| Risks and validation | Cover lost responses, duplicate submissions, stale progress, client exit/server restart, unattended conflict, cancellation, partial commit and undo, package upgrades, elevation and app/server identity. Verify an installed matching AOT package, ABI alignment, marshaling, collection enumeration where applicable, and teardown on supported Windows versions. |
| Completion, rollback and effort | An independent lifetime requirement is met with parity and tracked resource cost. Disable new submissions before reverting the packaged ABI, with in-flight jobs settled or reconciled first. **Large.** |

## Phase 7 — Remove adapters and enforce proven boundaries

| Field | Plan |
| --- | --- |
| Objective and prerequisites | Remove each temporary bridge after its last caller moves. Require evidence of a real independent consumer/test/build boundary before adding a project. |
| Affected surfaces and changes | Migrated `Files.App` workflow and `Files.Storage` adapters, composition roots and optional project/build checks. Introduce a narrowly scoped application project if the browse model, state and tests have stabilized and can compile without WinUI/COM dependencies. Check compiler references and AOT/trimming diagnostics; retain known-native and server dependencies in their owning projects. |
| Coexistence and expected benefits | Scope rules to migrated modules. Keep established settings, XAML controls, localization, package and provider behaviors. Removing fallback projections and infrastructure reduces maintenance; runtime savings need measurement. |
| Risks and validation | Watch reachability, resource, XBF and XAML references, startup and package payload, including x64 and arm64 and the x86 path where supported by Files' distribution. Build affected projects in sequence with repo MSBuild settings. Verify a packaged AOT build for reachability/boundary changes. |
| Completion, rollback and effort | No migrated caller uses the bridge, reference fences have scoped tests/checks and all remaining legacy paths are listed. Revert a fence or assembly move independently of behavior changes. **Small** per cleanup, **medium** for a proven assembly extraction. |

## Performance validation

### Baseline evidence available from this audit

ReFiles' existing `--browse-scenario` was run with `dotnet run --project tests/Files.Benchmarks/Files.Benchmarks.csproj -c Release -p:Platform=x64 -v:quiet -- --browse-scenario` against a clean archive of the audited commit on Windows build 26300, AMD Ryzen 7 9700X. The harness runs five samples per item count and reports the sample with median **total** navigation time. Other columns are from that same sample. The fake location is `HomeLocation` with generated items, so the notification pattern and raw times represent this particular ReFiles Core scenario. Allocation counts are process-wide GC counters for the sample interval. There were SourceLink warnings because the archived checkout had no Git metadata. [Scenario runner](../ReFiles/tests/Files.Benchmarks/BrowsePipelineBenchmarks.cs#L37) · [Sample selection](../ReFiles/tests/Files.Benchmarks/Program.cs#L21)

| Items | First generated item (ms) | First Core batch (ms) | Total Core navigation (ms) | Managed bytes | Item notifications |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | 0.0081 | 0.0146 | 0.2358 | 147,912 | 100 |
| 1,000 | 0.0037 | 0.0065 | 2.1325 | 1,450,072 | 1,000 |
| 10,000 | 0.0128 | 0.0246 | 23.5483 | 14,470,456 | 10,000 |
| 44,000 | 0.0090 | 0.0155 | 149.8999 | 63,290,976 | 44,000 |

No Files end-to-end values were collected. The checkout did not contain a commit-identified app executable to trace, the installed package versions alone could not identify the source revision, and the audit did not drive the UI. The ReFiles sample exercises no real Shell, disk, frame presentation or thumbnails. Do not use it as a Files baseline or infer a speedup. Phase 0 captures the product baseline before selecting a performance intervention. The architectural phases can be scoped by ownership, with performance hypotheses recorded separately.

### Product baseline protocol

Use the same machine, power state, OS build, storage device, package configuration (packaged Release x64 AOT as the primary target), display scaling and refresh rate, viewport, layout/sort/group/hidden settings, thumbnail sizes, provider and fixture hashes. Record app/server revisions, runtimes and PIDs. Separate app startup, storage cache and thumbnail cache state. Document how a cold run is obtained (a fresh fixture and process, with a controlled reset if truly cold OS cache is claimed). Distinguish cache warm-ups from measured runs. Keep raw ETL and an aggregate table of samples, include failures and cancellation separately, and alternate candidate and baseline runs after validating instrumentation overhead.

Begin with local SSD folders of 0, 100, 10,000 and 44,000 items, mixed files/folders, a photo folder and fixed sort/view settings. Add a sorted or grouped large view, naming and metadata edge cases, slow/offline UNC, remote/MTP or FTP where supported, recycle and archive paths, and rapid back/up, split/tab-close, scroll and cancellation. Use the same resulting item set and metadata before comparing implementations. For a new watcher or operations boundary, add churn and fault injection with temporary fixtures. Re-run on supporting x86/arm64 as appropriate for correctness. Keep platform-specific performance runs separate.

| Metric | Event boundary and reporting |
| --- | --- |
| Time to first visible item | Navigation intent timestamp to a frame presenting a real row from that generation in the active view. Record first provider item, first published batch and first realized row as intermediate spans. Correlate the generation-tagged realization marker with the next presented app frame from ETW; validate the correlation against manual observation or a timestamped screen recording on a few fixture runs. Treat inferred frames as a proxy unless the row is confirmed. For empty/errors capture first correct empty/error view. |
| Enumeration throughput | Report provider-enumeration start to end and counts/s, separating provider open, first record and sort/publish completion. Record raw provider and accepted/displayed counts, rejected entries, cancellation and backend. Include unfiltered matched cases for backend comparisons. |
| UI thread blocking | Use WPR/ETW CPU sampling and scheduling with UI and server PIDs. Correlate dispatcher drains and native/RPC waits. Report longest and p95 UI callback duration, UI runnable/blocked time and time above a frame interval in the navigation/scroll window. Distinguish CPU work from waiting and unrelated contention. |
| Frame responsiveness | Use ETW present/compositor events for the app window, accounting for refresh rate and idle intervals. During an active scroll/navigation workload report p50/p95/p99 frame interval, worst stall and late-frame rate against the display interval. Validate keyboard input, selection and scroll during the same window. |
| Managed allocations | Report per navigation or fixed scroll, and bytes per eligible item. Use GC allocation traces/profiling where supported by the deployed AOT configuration, and process-wide allocation counters sampled at correlated boundaries as a cross-check. Separate providers and UI/app-server totals, and note profiler sampling. |
| GC frequency | Report Gen 0/1/2 collections, pause count and total and p95 pause per scenario and minute of repeated work. Use GC ETW events if available and verify the instrumentation with process counters. Report absence of instrumentation explicitly. |
| Memory consumption | Sample app and server private bytes and working set independently and total the relevant processes. Record pre-run, peak, steady state and post-close/repeated workloads. Include managed heap and native/GPU image resources when possible. Separate an intentional warm cache from a rising retained set. |
| Thumbnail latency | From generation-tagged viewport interest to fallback icon and correct content image applied to the still-current row. Record request, cache hit/miss, extraction, decode/application and presentation separately. Measure p50/p95 and show cache-hit ratio, bytes and requests abandoned before apply. |
| Cancellation responsiveness | Separate intent-to-stale-publication cutoff, worker observed cancellation, and native task/handle release. Measure the next navigation's first visible row, residual queue size, and count of stale updates after a superseding request. Include close, slow provider and uninterruptible native calls. |

For the local workloads collect at least 30 post-warm-up samples per variant and condition for latency distributions where practical. Separate expensive cold and remote runs, record smaller sample counts and label tail estimates accordingly. Store fixture ID, outcome, counts and all raw timing/byte counters. Use the same trace settings on candidate and baseline, compare repeat runs, and establish a noise envelope before stating a pass/fail threshold. At review, agree on workload-specific tolerances with the measured variance and frame budget. An initial review trigger is a repeatable p95 first-visible regression above both 5% and one display interval on a matched local case, or more than 5% excess allocation/peak private bytes outside the repeat-run spread. Smaller but persistent regressions still require explanation. Zero stale publications, correct operation side effects and UI/ABI parity are correctness requirements independent of variance. For performance PRs require a targeted improvement beyond repeat-run noise, report any other metric regression, and defer changes with no reproducible win.

## First independently mergeable PR

**Code Quality: Add baseline tracing for standard folder navigation**

Take phase 0 through a first local baseline. Keep source modifications in that future PR to opt-in tracing at existing navigation, enumeration, dispatcher and realization boundaries. Ship the deterministic fixture specification, raw trace instructions and the baseline report with it. No scheduler, collection, backend, activation or persisted-state changes are necessary for the measurement. This PR gives subsequent changes the same stage boundaries and catches whether a candidate moves cost from enumeration to binding, from binding to image decode, or between the UI and server. It also makes stale completion observable before choosing where to introduce pane request ownership. Phase 1 is the first behavior-preserving ownership change after that baseline.
