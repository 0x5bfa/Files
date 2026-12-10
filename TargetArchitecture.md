# Target architecture

Keep the current Windows application, storage behavior and deployment, and make the ownership of each migrated workflow explicit. Start with one standard-folder pane in Files. Reuse the actual Files executors and controls, and adopt the ReFiles ideas that make ownership and lifetime independently testable. See the [existing Files dependency diagram and execution paths](ArchitectureAudit.md#files-today) and [ReFiles comparison](ArchitectureComparison.md).

## Dependencies and responsibilities

```mermaid
flowchart LR
    X["WinUI views and UI adapters<br/>Files.App"]
    A["Application state and use cases<br/>initially Files.App"]
    C["Consumer-owned typed contracts<br/>initially internal"]
    P["In-process adapters<br/>Files.App where needed, Files.Storage for native I/O"]
    H["Composition root<br/>Files.App startup and feature factories"]
    S["Existing Files.App.Server<br/>WinRT services"]
    N["Windows Shell, native APIs and filesystem"]
    H --> X
    H --> A
    H --> P
    X --> A
    X --> C
    A --> C
    P --> C
    P --> N
    P -. "Generated WinRT client" .-> S
    S --> N
```

Arrows represent permitted dependency direction. The application invokes provider behavior through consumer-owned contracts. The process boundary remains explicit. Moving native work in this diagram means defining the owning boundary for migrated code. Files' current UI-specific Shell interactions can remain in their owning adapter.

| Layer | Responsibilities and constraints |
| --- | --- |
| Presentation | WinUI controls, frame routing during migration, UI-owned view models, selection gestures/focus, collection notifications, formatting, localization, status, dialogs and commands. Map captured UI intents to the current pane or operation and render published application state. Use `ListedItem` as an existing projection while migrating its backing policy. Dispatch UI mutations to the owning window. [Current layout adapter](src/Files.App/Views/Layouts/BaseLayoutPage.cs#L511) |
| Application | Own browse request lifecycle, current pane state, view preference application, logical selection, ordered item changes and operation policy for migrated features. Eventually own logical window/tab lifecycle when the existing frame-based behaviors have equivalent tests. Operate on typed location, item identity, minimal metadata, results and intents. Depend on provided capabilities and contracts, with UI prompting represented as a decision that returns to the application. [Reference browse session](../ReFiles/src/Files.Core/Browsing/BrowseSession.cs) |
| Contracts and models | Keep a small model for each boundary. Model identity and display values separately, and carry provider-defined equality and known/unknown metadata semantics. Expose a narrowly typed result for missing, denied, unavailable, canceled or partial behavior only when the caller uses the distinction. Prefer known types and static composition. Start with internal contracts owned by callers and extract a shared contracts assembly only when a real crossing requires it. [Reference identity](../ReFiles/src/Files.Core.Contracts/Browsing/Projection/StorableKey.cs) |
| Platform adapters | Implement lookup/enumeration, provider change watching, metadata, thumbnails, operation executors and Shell-specific actions. Use Files' existing Win32 fast path and storage fallbacks, choosing by location and required semantics. Keep thread-affine resources and handle release in the native owner. Use existing CsWin32 and `STATask` capabilities, and keep UI-required owner windows and prompts at the edge. [Current storage project](src/Files.Storage/Files.Storage.csproj) · [Native workers](src/Files.Storage/Windows/Managers/STATask.cs) |
| Composition and deployment | App startup creates process services and wires explicit pane dependencies through a factory or constructor. Scope window state to a window and pane state to the durable pane or independent column. Dispose in ownership order. Keep projection activation and server composition distinct from app DI. `Files.Shared` continues to hold existing generic helpers and shared data. `Files.App.Controls` stays UI-only. Favor a demonstrable application-layer separation inside `Files.App` initially; a later AOT-compatible assembly is justified when a pure test/build or reuse boundary needs it. [Current startup](src/Files.App/Helpers/Application/AppLifecycleHelper.cs#L281) · [Existing package contract](src/Files.App/Files.App.csproj#L162) |

Enforce the initial separation with review and a scoped architecture check once migrated code exists. The application slice may use BCL abstractions and its own contracts. WinUI, dispatcher, Windows storage/COM types, global active context, and server projections belong at composition, platform or UI edges. When moving the application slice to an assembly, check real compiler references. Keep UI-specific Shell integration and native declarations in their owning projects. Avoid moving files solely to align folder names.

## State ownership and update protocol

| State | Authority and lifetime | Other consumers |
| --- | --- | --- |
| Persistent settings, quick access, history and other app-wide data | Existing process settings and persistence owners. Keep current formats. Folder or window view settings are applied by the respective owner, with a well-defined settings change input. | Controls and panes project values or send edits through the owner. |
| Open tabs, active tab, active pane, split and layout topology | Existing owner during migration. Later, a per-window logical owner with durable tab and pane identities. Each PR switches one source of truth. | WinUI tab and pane views forward user intent and project active state; command context resolves it once per command. Existing external activation routing remains. |
| Current location and navigation request | One pane-level owner for the migrated path. The owner assigns a new request identity before doing provider work. Frame history remains authoritative until logical history replaces the tracked portion. | Page, toolbar, status and settings derive displayed values from the commit. A layout change carries the existing pane identity and selection rules. |
| Ordered directory items and watcher state | One ordered projection per active browse request. Native provider holds the watcher, and the pane coordinates activation, live updates and recovery. | A binding adapter applies ordered deltas with an explicit reset for recoverable version gaps, incompatible controls or full reload. |
| Logical selection | The pane owns selected item keys when the selection slice migrates. Start with the rules Files already uses for the supported folder type and map rename/recycle events where identity changes. | Selection gestures and control focus stay in the view. The controller sets selection from user intents; adapters reflect published state with feedback guards. Command invocation captures selection and destination once. |
| Images, row realization and transient input | Dispatcher-owned view state, including decoded images, focus/anchor behavior required by each control, rename affordances and drag interaction. Encoded cache entries belong to the chosen cache owner. | Providers receive typed enrichment requests. Results are checked against current pane request, item key, presentation revision and rendering parameters before application. |
| File operation and progress | One operation owner for a captured command request, independent of active tab changes. Initially the existing in-process orchestration and executors. Preserve current cancellation and history semantics. | Status Center displays progress and results. UI resolves collision/elevation prompts through its owner. Only an explicitly adopted server job gains a server lifetime. |

The browse pipeline orders intent, provider work, conditional state application, and view projection. One owner accepts or discards every result per request. Do not clear current UI state simply because a new request was created; retain Files' current transition and error presentation in the pilot. For a later change in transition policy, specify when location, title, history, selection and error become visible together. ReFiles' tentative projection/rollback offers a design reference, but retaining two large folders and watchers requires a concrete UX justification. [Reference rollback](../ReFiles/src/Files.Core/Browsing/BrowseSession.cs#L625)

```mermaid
sequenceDiagram
    participant V as WinUI view and binding adapter
    participant A as Pane application owner
    participant P as Storage adapter
    V->>A: Navigate or refresh intent
    A->>A: Start request and cancel predecessor
    A->>P: Enumerate and watch with request token
    P-->>A: Batch, change or completion
    A->>A: Validate request and update ordered state
    A-->>V: Publish matching version and changes
    V->>V: Apply on owning dispatcher
    V->>A: Selection intent with item keys
    A-->>V: Canonical selection and command state
```

The lifetime boundary also applies to watcher overflow, enrichment and queued dispatcher callbacks. A superseded request cannot change progress, history, item state or selection of its successor. A queued input from a disposed page must be dropped even if the pane still exists. A native call may continue after cancellation. Define cancellation acceptance (no more stale writes) and actual completion (work and resources released) separately.

## Threading, notifications and performance constraints

- Keep native filesystem blocking I/O away from WinUI and preserve apartment/COM ownership. Use unconditional enqueue at existing protected WinUI entry points and keep no-inline failure behavior. UI callbacks can capture row ranges, gestures or intents cheaply. They cannot start synchronous COM entry calls under realization, layout or binding. [Deferred entry](src/Files.App/Views/Layouts/BaseLayoutPage.cs#L1450) · [Dispatcher helper](src/Files.App/Extensions/DispatcherQueueExtensions.cs#L12)
- Make concurrent listing and watcher ordering explicit. Serialize updates per pane through a defined owner, use bounded outstanding work at new cross-thread producer/consumer boundaries, and coalesce or recover from a known current view when a consumer falls behind. Watcher start, catch-up and error scheduling must preserve convergence through initial listing and directory mutation. Await owned consumer work or hand cleanup to its owner before disposing the token/handle across an unfinished native call.
- Project minimal metadata at first publication. Keep existing stable sort/group semantics, use control-compatible bulk updates and avoid forcing a full snapshot on every UI request. Recycle decoded images and test background tabs and grouped views. Extra item models, buffers, caches and event payloads need a demonstrated owner and measured cost. A realized row count measures UI virtualization and must be recorded separately from materialized item count.
- Retain the App/Server split. Any future WinRT contract changes must preserve `ServerAsync` completion delivery; typed DTO semantics; generated production bindings and closed collection/async exposures; `IIterable<T>` and `IIterator<T>` proxy registration where required; HSTRING struct layout and null/empty semantics; packaged executable and WinMD identity; and absence of callbacks while holding server locks. Verify cross-process enumeration, process exit, cancellation and server restart on supported builds. [Files interoperability rules](AGENTS.md#winrt-server-and-client-interoperability) · [Completion wrapper](src/Files.App.Server/ServerAsync.cs)
- Native AOT remains an acceptance condition. Use constructor wiring, generated serialization/bindings and statically known type registrations. Verify analyzers and publish/package separately when changing reachability. Keep app-internal UI objects and raw COM pointers out of application contracts. [Existing x64 publish profile](src/Files.App/Properties/PublishProfiles/win-x64.pubxml)

The first milestone retains the current UI, process topology and storage engines. Its architectural outcome is one testable owner for the standard-folder browse request. Throughput, memory and responsiveness are separate release decisions tied to the [measurement plan](MigrationRoadmap.md#performance-validation).
