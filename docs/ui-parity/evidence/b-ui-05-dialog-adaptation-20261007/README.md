# B-UI-05 detached layout evidence

Every PNG in before/after is **SIMULATED_LAYOUT**, a detached client-content render.
No Window.Show, native popup, native input or SQL. No matched legacy runtime.
The baseline12 state renders use the verified651c11c WPF assembly; the after12
renders usee3c2604, tool/tested sourcebfc159f. All24 original PNGs were viewed
and copied without alteration. Source/binary/tool SHA and actual process exits
are in the JSON receipts; image SHA256 and dimensions are in manifest.json.

The probe injects synthetic long presentation text and uses synthetic public ports.
Requested client dimensions derive from the source fixed/minimum client geometry,
not a measured native HWND. DPI125/150/200 render-scale trials keep the same DIP
layout; they do not test native per-monitor rounding, resources, frame/placement.
Only the 100% raster is exported. Foreground/background belong to the actual View;
window chrome is excluded. This package cannot be used as native GUI acceptance.

Initial typed failures and the fail-closed native launch gate are preserved in
../../dialog-adaptation/. No former31-state matrix was rerun. All screenshots and
this embedded evidence bundle are B-branch review material, excluded from integration/main.
No product icons are excluded or removed.
