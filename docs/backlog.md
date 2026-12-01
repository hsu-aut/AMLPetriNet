# Backlog

What is open on the Petri net modeler (PetriNet.js) and on AMLPetriNet, in the
order the work is done. A box is ticked when the work is finished, tested and
committed. Publishing, tagging and deploying are done by the maintainer.

## Block A: tidy up AMLPetriNet

- [x] A1. README: a section for plugin users who do not build the plugin (take
  the nupkg from the GitHub release, add the folder as a source in the PlugIn
  Manager, install).
- [x] A2. A screenshot for the README: a real net (`examples/paper`) with the
  findings panel open, taken with Playwright, in `docs/`, about 150 KB at most.
- [x] A3. Pointers to AMLPetriNet in the READMEs of fpb-aml-editor-plugin
  (AMLFPB.js) and fpb-aml-mapper. Committed locally only.
- [x] A4. CI: a time limit for the PNML grammar step (`timeout-minutes: 5`) and
  for the job.

## Block B: one list of findings instead of two

The plugin shows the structural findings PT01 to PT11 in its WPF table, the
behavioural findings PT12 to PT21 are in the panel on the canvas.
`Findings.setHostFindings` was built for this and is not called. The goal is
that all findings appear in the panel.

- [x] B1. A bridge message from the host to the page carrying the structural
  findings (rule, severity, element as PNML id, message). The plugin sends it
  after each check of its own, the web application likewise.
- [x] B2. An edit drops the behavioural findings as before; the host's findings
  stay until the host sends new ones. A finding about a deleted element is not a
  link.
- [x] B3. With the panel closed, the Analyse button shows the host's number of
  errors and warnings.
- [x] B4. The WPF table stays for now: it also carries read warnings and the
  conformance report.
- [x] B5. Tests: node tests for Findings, `verify-findings.mjs` adapted, a bridge
  test for the message, a plugin test for the message.
- [ ] B6. (Built and committed in PetriNet.js as 0.2.0; the tag and the lock file wait for the push.) PetriNet.js v0.2.0 (behaviour change, CHANGELOG). AMLPetriNet follows
  on a branch until the tag is pushed; the lock file is renewed only then.

## Block C: prepare the release

- [x] C1. Plugin 0.1.18 (csproj and Metadata.xml), built, nupkg in the plugin
  manager's source folder. Done 2026-11-14, commit 91a47ce.
- [x] C2. A release note that sums up what the plugin gained since 0.1.15.
- [x] C3. Redeploy of aml.fpbjs.net/pt/ (Azure `pt-aml-mapper`). Done
  2026-11-14, checked against the live URL.

## Block D: browser tests move to PetriNet.js

- [x] D1. The checks that only test the modeler (simulation, findings, states,
  paths, invariants, steps, export, arrange, labels, tokens, pages, roundtrip)
  move to PetriNet.js, with a test page of their own and into its CI. Bridge,
  interop, SVG and web application stay here. The check of coordinate numbers
  (`verify-numbers`) moved with them, since it tests the modeler alone.

## Block E: the Net menu

- [x] E1. PetriNet.js 0.2.1: the play clock stops with the run (tagged v0.2.1).
- [x] E2. The page answers `simulate` and `analyse` (`web/src/bridge.js`, checks in
  `verify-bridge.mjs`).
- [x] E3. The plugin's Net menu has Simulate and Analyse (`NetMenuState`, tests).
  Merged into `main`; the lock file points at PetriNet.js v0.2.1.
- [x] E5. Export SVG during a run shows the document's marking (decision 8a.2 of
  the menu plan): PetriNet.js 0.6.1 (built; the tag waits for the push).
- [x] E4. Tried in the real AML Editor 6.4.3.8 (2026-11-17, plugin 0.2.0): Net menu, examples,
  Write Analysis Result and its undo step, a stale stamp removed by Update, LaTeX export, link, PNG
  and SVG round trip, a 300 place ring analysed in 0.5 s. It found that an Update wrote every value as
  an undo step of its own (1200 elements took minutes); fixed in 382b252. Version, release note and
  tag are the maintainer's.
- [x] E6. (Count fixed 2026-12-01: an element counts as updated only when its XML changed. The 10 s for a
  no-op Update of 1200 elements remain; at the sizes people draw it is under a second.) The Update message counts every element it visited as updated ("33 updated" for one
  renamed place); it should count what changed. A no-op Update of 1200 elements still takes about
  10 s in the editor (`PtNetUpdater.ReadWiring` and `CaexToPtNet.ResolveEndpoints` walk the links).

## Block F: `ptmap analyze`

Plan and decisions: `plan-ptmap-analyze.md`.

- [x] F1. PetriNet.js 0.3.0: `net.js` and `analyseData` (tagged v0.3.0).
- [x] F2. The analysis bundle (`web/src/analysis.js`, `dist-node/`, `verify-analysis.mjs`).
- [x] F3. `ptmap analyze` with text and JSON (`dotnet/PtMapper.Tool/Analysis/`, tests
  in `AnalyzeTests.cs`). The lock file points at PetriNet.js v0.3.0.
- [x] F4. Review done, merged; CI runs with `PTMAP_REQUIRE_NODE`.

## Block G: CITATION.cff

- [x] G1. `CITATION.cff` in PetriNet.js (0.3.0, names ptn-js as the work it forks)
  and in AMLPetriNet (0.1.18). No ORCID and no preferred paper: the author adds
  them. The version and date are to be updated with each release.

## Block H: net classes, Commoner, workflow nets

Plan and decisions: `plan-net-classes.md`.

- [x] H1. PetriNet.js 0.4.0: classes, structural proofs, soundness, with a
  differential test against the search (built; the tag waits for the push).
- [x] H2. AMLPetriNet follows: `ptmap analyze` reports classes, proofs and the
  verdict; on a branch (`net-classes-follow`) with the lock on `file:` until the tag.
- [x] H3. Review of PetriNet.js 0.4.0 done and its findings fixed. Waits for the tag.

## Block I: the properties panel

Plan: `plan-properties-panel.md`.

- [x] I1. PetriNet.js 0.5.0: the panel, a shared side of the canvas, a weight of 0 refused
  (built, reviewed, findings fixed; the tag waits).
- [x] I2. AMLPetriNet: a label click is reported as its element, the option is passed
  through (`web/src`).
- [ ] I3. Tried in the real AML Editor: a narrow pane, edit, Update, attribute window.

## Block J: the search in a Web Worker

Plan: `plan-web-worker.md`.

- [x] J1. PetriNet.js 0.6.0: worker, progress, Stop, fall back, promises (built; its
  review is running; the tag waits).
- [x] J2. AMLPetriNet: the bridge awaits the analysis; an import during it is answered
  once with the reason; the plugin says "Analysing the net" (on a branch with the lock
  on `file:`).
- [ ] J3. Tried in the real AML Editor: a large net, the canvas pans while it runs (this
  tests the Blob worker under the virtual host); the proxy sends no CSP that blocks `blob:`.

## Planned, waiting to be built

Nothing: the three plans are built (blocks H, I, J).

## Built 2026-11-17 (branch `feature/examples-web`, one release)

- [x] Example nets (PetriNet.js `examples/`, web application menu and start card).
- [x] Analysis result in the document (`PtAnalysisStamp`, `ptmap analyze --write`, Net menu entry,
  undo, out-of-date row). Open: try it in the real editor (undo, Ctrl+Z on the canvas).

## Planned, waiting to be built (2026-11-16)

- Take a marking, search further, say why (ideas 1 to 3): `plan-marking-search-why.md`
  (decided). PetriNet.js minor version, then AMLPetriNet follows.
- [x] `ptmap explore`, SARIF and JUnit (ideas 8 and 9): `plan-ptmap-formats.md`, built on branch
  `feature/ptmap-formats` (needs PetriNet.js 0.8.0, tag set by the maintainer).
- Write the analysis result into the document (idea 10): `plan-analysis-stamp.md`
  (decided 2026-11-16: yes, on an explicit command only).
- Example nets as a library (idea 4): `plan-example-nets.md` (decided). The nets need to be
  looked at by the author once (layout, sources).

## Changes from other work

Read this before continuing here: work driven from another repository changed this one.

### 2026-12-01: the follow list no longer pulls the tab to the front (Demo-Kette, AML strategy meeting)

- **Why:** in the demo of one AML document in all views (FPB, 3D, OPC UA, Petri net), the 3D view could not stay in
  front while the net followed the plant: every plant step brought the AMLPetriNet tab back.
- **What:** `OnPlantRow` called `PlantGrid.ScrollIntoView(row)` also while the plugin's tab was hidden; WPF then asks
  the editor's dock to bring the pane into view. It now scrolls only while the list is visible
  (`PetriNetPlugin.Follow.cs`).
- **Branch:** `feature/follow-plant-example`, commit 6851e4b, local. Tests 89/89. Checked in the editor 6.4.3.8: the 3D
  tab stays in front while the net follows. Installed in the user's editor over the 0.1.15 folder for the meeting.

### 2026-11-28: following the plant (AMLOpcUa idea programme, idea 21)

- **Why:** the net shows and checks what the plant does. AMLOpcUa (another editor plugin)
  keeps values bound to OPC UA nodes live in the document; a value bound to a transition fires
  it in a run, and a step the net does not allow is a deviation. The plugins share no code and
  no channel, only the document (shown in the real editor 6.4.3.8 for the AML 3D Viewer first).
- **Branch:** `feature/follow-plant` on `feature/examples-web` (1b75c6c), local, not pushed,
  not merged. PetriNet.js is unchanged (its simulation has `fire`, `markingOf`).
- **What changed:**
  - plugin: `Follow/` (`SignalBindings`, `SignalEdges`, `PlantFollower`, and `ValueWatch`,
    taken as source from the AML 3D Viewer with its tests), `PetriNetPlugin.Follow.cs`
    (Net menu Follow Plant, Bind Signal..., Remove Signal Binding; the Plant list under the
    canvas, Save events...), hooks in `PetriNetPlugin.xaml(.cs)`;
  - bridge: messages `plantEvent` (host to page) and `followed` (page to host), in
    `Bridge/BridgeMessage.cs`, `Bridge/PtWebView.cs`, `web/src/bridge.js`, `web/src/follow.js`;
    a refused transition gets the canvas marker `ptn-deviation` (style in `web/index.html`);
  - tests: `FollowPlantTests.cs`, `PlantFollowerTests.cs`, `ValueWatchTests.cs`,
    `BridgeMessageTests.cs`, `web/src/follow.test.js`, checks in `web/tools/verify-bridge.mjs`;
  - docs: [follow-plant.md](follow-plant.md), README.
- **Writes into documents:** only Bind Signal / Remove Signal Binding (a SignalInterface named
  `FollowSignal` on the transition and the value, an InternalLink in the net element); they remove
  only what they wrote. The mapper ignores these links.
- **Message changes:** `simulate` takes `restart`; `plantEvent`/`followed` carry `session`,
  `followed` carries `notRunning`.
- **Ledger with the review and its fixes:** `AML/_werkbank-amlopcua/petri-follow/ledger.md`.

## Ideas

See `ideas.md`. Items 5, 6, 7, 11 and 12 are not planned.

## Later, by the author

- Publishing `petrinetjs` on npm. Not soon; until then the package is installed
  from a tag of the GitHub repository.
