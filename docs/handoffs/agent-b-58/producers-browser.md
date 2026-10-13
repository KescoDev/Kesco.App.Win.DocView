# B58: exact producer/browser handoff to A

## Followup accepted assignment 746e94d4 — final B source

**Use B `6722a1f8c394a38494937ad2d526c72dccef6e4f` with frozen A `1a9b5379d9f8507a2cdad4fc77ac99084079fa68`.** The earlier A6ffa/Bafa4c159 description below is historical evidence, not the final followup snapshot. A1a9b5379 now registers all three display owners and binds both standalone workflow VMs. B's missing actual workflows are implemented as follows:

| Actual workflow method | Bound producer | Role / transition |
| --- | --- | --- |
| Creation.TypesAsync / ContractsAsync | ElectronicFormCreationViewModel | List, including initial read and pagination |
| Creation.NewAsync | ElectronicFormCreationViewModel | Browser for selected-type reauthorization/preparation and open |
| Creation.ChildAsync | ElectronicFormCreationViewModel | List for contract discovery/selection/reauthorization; InstallAsync switches to Browser for Show/Clear |
| Creation.RecheckAsync | ElectronicFormCreationViewModel | List before an accepted plan; Browser while an accepted editor is visible; any new Show/Clear in InstallAsync uses Browser |
| Editor.OpenAsync / ObserveAsync / RecheckAsync | ElectronicFormEditorViewModel | Browser; nested preview content execution can override with its own Content binding |
| Both StopAsync | Respective workflow VM | Drain commands first; Browser only for final Clear |

All routes are inside actual execution, restore the caller in finally/using, and remain active through awaited service/reader cleanup. AsyncUiCommand executes these operations directly with mutual command exclusion; there is no extra channel in these two VMs requiring a fabricated enqueue-context mechanism. Existing preview/editor channels retain their separately tested B58 handling.

### Native icon projects: exact patch for A

Apply [browser-icon-projects.patch](browser-icon-projects.patch) to the two **A-owned shared csproj files** before integrated execution. `git apply --check` passes on the B source project files. The patch adds ApplicationIcon pointing to the original tracked multi-frame ICO and embeds that same file under **`DocView.Browser.Icon`**, independently in each browser assembly. It does not use the WPF assembly resource name and adds no asset copy, generated PNG, package or project reference.

B's Chromium Window sets Icon from the frozen original ICO resource; its existing lifespan handler denies independent popups, so no allowed Chromium top-level popup is omitted. B's LegacyOwnerWindow and LegacyPopupWindow57 each own original/small/big Icons, explicitly apply WM_SETICON after HWND creation, and dispose the icons after the Form/HWND. A missing resource fails explicitly rather than silently falling back to a default icon.

The initial native regression exposed that reading WM_GETICON during Form handle creation returned no installed icons. The final explicit application corrected this; **small and big handles are confirmed on both actual MSHTML main and popup HWNDs**. CEF-host builds with the same exact project patch; actual CEF runtime is NOT_RUN.

Final combined native tree is `100ade5544e8ae17be807654dab9f9a72f4ab4e1`, with exact own overlays/helper blobs recorded in the followup manifest. The focused 40-test run used the earlier workflow product snapshot/tree recorded there; later changes affect only native icon hooks/proof, not those VM routes. A still performs actual standalone workflow list/browser UI validation and final stamp/dirty integration independently.

---

B source: `afa4c159228096f14d40678bca0d00320ac85a8b`. Counterpart API: A `6ffa3a690ddbf732ac990e708754bde75e74577f`. Do not use a moving ref as validation evidence.

## Producer identities

`DatabaseActivity.RoutePanel(producer, role)` now runs inside the actual work delegate/serial consumer, including work queued before the UI event. A owns the registrations and bindings below.

| B actual producer | Identity to bind | Role |
| --- | --- | --- |
| Preview full page / session content / detail / overlay recomposition | Current PreviewViewModel | Content |
| Viewport thumbnail batch / image read | Current ViewportThumbnailViewModel | Thumbnails |
| Editor full page / detail / annotation read | Current DocumentEditorViewModel | Content |
| Editor thumbnail worker | Its owner DocumentEditorViewModel, not the nested worker | Thumbnails |
| Signature load / add / remove | Current active DocumentSignaturesViewModel (DocumentSignaturePanelViewModel.Active) | Signatures |
| ElectronicFormViewModel Resolve/Show serial consumer | Its PreviewViewModel, not ElectronicFormViewModel | Browser |

The editor actor is a separately started channel consumer. Each admitted Pending captures `CurrentPanelOwner`; execution restores that GUID. Unbound work and the actor's background lifetime explicitly clear any inherited panel route. A canceled caller cannot cause unfinished provider work to inherit a subsequent caller's panel. No public editor DTO or protected host was changed.

## Required display owner registration

ElectronicFormDisplay now calls `EnterPanelLoadingAsync(surface)`. The exact ContentControl passed to its constructor must already be registered. DocumentContentSurface's frozen Browser registration satisfies its preview route. **ElectronicFormWorkflowWindow must additionally register its local `web` before invoking `displayFactory` or constructing ElectronicFormDisplay.** This file and registration lifecycle are owned by A in task58; B has not edited it.

Minimal owner wiring using A's own internal API:

```csharp
// Retain as an owner field, not a constructor-local using.
DatabaseWaitCursor.PanelRegistration? browserPanel;
// Immediately after creating the exact web ContentControl, before displayFactory:
browserPanel = DatabaseWaitCursor.RegisterPanel(web, "Browser");
```

Dispose the registration in the owner's final close/cleanup path **after** pending Initialize/Resolve/Show has drained and `browser.ClearAsync` has completed. Constructor failure must also dispose it. Do not register a parent instead of `web`, dispose on temporary Unloaded, add a global fallback, or register secretly inside B's display. Bind any workflow SQL producer through its real A-owned controller identity. Final A combined validation must exercise main/child workflow windows as well as the preview display; B's fixture explicitly registers both visible controls and is not proof that the unmodified workflow owner is ready.

## B57 stamp API is unchanged

[The existing exact stamp handoff](../agent-b-57/stamp-removal-refresh.md) remains applicable: the optional `refreshOverlay` callback, `DatabaseNotification.SignatureOverlay`, and `PreviewViewModel.RefreshOverlaysAsync(scope, token)` retain their signatures. No B-side API incompatibility was found in the frozen source. A owns composition, main/child/picker delivery and dirty-editor policy; the callback must enter the existing root queue rather than repeat a mutation or invalidate base thumbnails. B's source/fixture checks do not close those UI integration gates.

## Native browser icon hook

Task58 requests A's exact resource/csproj handoff before B wires the native browser hook. No such browser-host resource/build handoff was included in frozen A6ffa or the B58 assignment. B has not copied the WPF asset into a shared project, guessed a resource identifier, or changed the shared csproj. This remains an explicit A-to-B handoff gate, not a claimed completed browser icon change.

## URL behavior

The document engine adapter now accepts the fragment already accepted by the navigation policy. Selector routing restrictions are unchanged. Main/separate legacy string construction is preserved: fragment-contained parameters remain fragment-contained and are not sent in HTTP GET. HTTP/HTTPS, origin policy, user-info rejection and the document URI limit remain enforced.
