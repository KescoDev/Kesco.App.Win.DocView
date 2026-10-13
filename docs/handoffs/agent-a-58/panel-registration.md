# A58 frozen panel contract

A owns visual registration; B owns actual Core/form/signature/thumbnail producers.

* `DatabaseActivity.RoutePanel(producer, role)` must be entered **inside the actual LatestOperation/serialized consumer**, including retry/reload paths. Roles are exact case-sensitive `Content`, `Thumbnails`, `Browser`, `Signatures`, `List`. Unbound producer clears an inherited route; background work must not borrow an unrelated panel.
* `DocumentContentSurface` registers `web` before creating its display and binds its PreviewViewModel for Content/Thumbnails/Browser. `DocumentEditorSurface` binds its editor for Content/Thumbnails. `DocumentSignaturesPane` binds the current active signature ViewModel; replacing it disposes the previous binding.
* `ElectronicFormWorkflowWindow` registers its `web` as Browser **before displayFactory**, and choices as List. Editor and creation ViewModels are bound for Browser/List. Their producers must route the appropriate role inside their real consumer. A alone edits this window's lifecycle.
* `EmployeeProfileWindow` also uses ElectronicFormDisplay and registers its surface as Browser. This is the third actual display owner, beyond reusable content surface and standalone workflow.
* ElectronicFormDisplay (B) borrows `DatabaseWaitCursor.EnterPanelLoadingAsync(surface)`: exact surface must already be registered. Do not RegisterPanel there, and do not use ambient dispatcher-only ownership. Loaded releases only the page lease, not live SQL/reader cleanup leases. Long-lived connections alone are not busy work.
* Registration is one per FrameworkElement; duplicate registration throws. Disposal follows owned command/browser drain. NativeBrowserWaitProjection resolves logical/visual ancestors and re-resolves on Loaded; disposal unsubscribes and clears only its own HWND projection.
* A routes list/scanner and picker consumers at execution. Mixed/full root reconciliation uses the list route, while B producer routes must override it with their own bound content role.

## Native browser icon handoff to B

A WPF assembly embeds original multi-frame ICO as resource `DocView.LegacyIcon` (`Assets/Shell/DocView.ico`). Window policy already uses the original ICO. B-owned BrowserHost/LegacyBrowserHost projects should consume this exact original ICO via link/resource from that tracked path, set ApplicationIcon, and apply the icon to their owned native top-level HWNDs. Do not substitute a generated single-frame PNG or copy integration source into A commits. B publishes the exact hook and source SHA for combined validation.

## Overlay seam

Program's signature factory supplies B57 `refreshOverlay` to `MainWindow.PublishSignatureOverlay`. The existing root notification queue consumes pure typed overlay batches before source reconciliation. Receipt hints survive Queue RequestReconciliation/overflow in a separate bounded owner store; each matching view gets a pending scope with its own current origin. Inactive/busy views retain pending work; readiness/activation signals use typed queue events. Mixed/full invalidation still executes its original source path and then applies composed-pixel refresh. Dirty inline Cancel retains the receipt without repeating mutation or repeatedly prompting the same draft. No protected editing host is read or changed.

Source checkpoint is published in the A58 commit containing this document; final report records the precise commit pins and available combined checks.

## Follow-up after native/standalone review

Native hooks stay with B. Shared project resource edits stay with A. Supply an exact patch for `src/DocView.Browser.Host/DocView.Browser.Host.csproj` and `src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj`, with original ICO linked from `../DocView.Presentation.Wpf/Assets/Shell/DocView.ico`, explicit logical resource name (recommended `DocView.LegacyIcon`) in each assembly, and ApplicationIcon. The WPF embedded resource is not available implicitly to a browser executable. A applies the pinned patch before the final combined snapshot; B supplies the native HWND/popup consumer implementation using that same explicit name.

Actual signature route in B source is on **DocumentSignaturesViewModel (Active)**; this matches the existing visual binding. ElectronicFormViewModel uses its PreviewViewModel for Browser, also bound by the content surface. Standalone editor/creation are independently bound for List and Browser; B's two workflow VMs must override outer route inside each real phase.

An accepted overlay dirty review keeps the notification phase alive while its owned review window temporarily deactivates main. Cancel retains the pending receipt and suppresses re-prompting the same draft. Failed rendition retains feedback and requires an explicit new hint or completed later load; no automatic retry loop. Ordinary inactive/busy view delivery remains deferred.

Final icon contract supplied by B `07362c5b` / source `6722a1f8`: both browser project files apply the exact `browser-icon-projects.patch`, ApplicationIcon and independent embedded **`DocView.Browser.Icon`**. This supersedes the suggested resource name above; B's native consumers use the supplied browser name. The original WPF resource remains `DocView.LegacyIcon`. Both resources refer to the same tracked multi-frame ICO.
