# Proposed DIV166 — responsive startup failure surface

Source: legacy Program/MainForm startup error handling and SplashForm; new runtime
requires first paint before slow configuration and closeable SQL diagnostics.
Decision before entry point activation: run an explicit WPF startup lifetime;
configuration/SQL initialization errors close the cabinet immediately and retain
a small closeable error window on the same Dispatcher. The error surface displays
only stable configuration issue/key (or generic StartupFailure), never raw credentials.
Consequences: no modal MessageBox or hidden/crashed first window, no arbitrary delay;
failure exits1 after the user closes the owned surface. Forwarding/helper/UDC paths
retain their existing admission and do not acquire an ordinary splash owner.
Verification: actual entry point normal/invalid-config startup, first paint before
configuration, one completion/close, owned process drain. Coordinator merges this
proposal into the sole DIV register after review; no separate user approval claimed.
