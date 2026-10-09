# STARTUP-SPLASH-01 — exact A presenter/resource handoff

Acknowledgement: coordinator f32e6d4ba5b4a80dd6063bd378ab55535057a0ba,
ownership27. The new presenter is implemented and tested independently; shared
startup/IPC activation remains B's gate. No moving B source was merged.

## Asset and packaging

Read-only legacy cda8bc4eb27e7c72189ed40781b1d10cbebf1537,
Kesco.App.Win.DocView/Forms/SplashForm.resx, cabinet.Image is a direct GIF89a,
3632 bytes, 209x218. Source RESX SHA256
34DC4137C98B05017D77DDB731C4A812BDE0F9D59E86F7CB6FE91E819BA47767;
extracted Assets/Startup/LegacyCabinet.gif SHA256
5ADAE8BE80466D576E1D05967542110B458508F488C182328BCD4A3948E2A657.
The WPF Resource item embeds those exact bytes in DocView.Presentation.Wpf;
actual GetResourceStream SHA verification passed from an independent TEMP cwd.
No legacy folder/network/System.Drawing dependency or generated replacement.
Legacy 336x272 composition, 209x218 cabinet, Verdana bold23DIP caption retained;
RU/EN/ET captions are source-derived. DIV164 records WPF/Topmost decisions.

Embedding in the presentation assembly supplies the single-file/private-runtime
package input. Actual newly published package verification is USER_DEFERRED;
the old bb2640f/4fdb22f packages do not contain this change.

## Single lifecycle owner: B integration steps

1. After admission as the new interactive main owner (never a forwarding second
   process, helper or headless invocation), construct StartupSplashPresenter on
   the running WPF Dispatcher. No SQL/config/heavy-helper work before it.
2. Await IStartupSplashLifecycle.PresentAsync(token) from async Dispatcher startup.
   It completes after actual ContentRendered; do not sync-wait before Application.Run
   or use DoEvents. Move heavy initialization off the UI thread using existing
   cancellation/ownership rules; a returned first paint does not authorize blocking UI.
3. UpdateLanguageAsync after authoritative locale becomes available. The initial
   RU cabinet caption/resource requires no registry, environment or SQL access.
4. Use the existing explicit startup shutdown policy: the splash may become
   Application.MainWindow as the first shown Window. Assign the actual main window
   before closing the splash and keep startup failure/error UI alive. Do not let
   OnMainWindowClose/OnLastWindowClose terminate startup on splash closure.
5. Signal CompleteAsync(MainReady) only after actual main ContentRendered and its
   interactive/empty/error/loading state is admitted. Never wait for lazy pages,
   thumbnails or all external integrations. No minimum duration/success timeout.
6. On fatal error/cancel/shutdown signal the corresponding completion in the same
   owner's finally; dispose before Dispatcher termination. The first terminal
   signal wins and closes/releases once. WPF Application.Shutdown can close windows
   before Dispatcher.ShutdownStarted: an unsolicited Window.Closed cleans up as
   Cancelled. Explicit CompleteAsync(Shutdown) preserves the semantic shutdown reason.
7. Keep the SQL presenter independently usable: splash has no Topmost/taskbar/activation
   grab, no SQL notification suppression, modal dialog or owned child process.

## Actual scoped evidence

Build DocView-B19-splash-final-build-3a0d199e4c4046d8adf427f6c0fe9749:
zero warnings/errors, finite owned supervisor normal exit and released mutex.
GUI DocView-B19-SplashUi-60dd130f1e8942c1bdf6050471918b42:
29 assertions PASS, native DPI96, real visible HWND and actual WPF image screenshot
legacy-splash-native96.png inspected outside Git. FirstPaint precedes controlled
startup work; actual synthetic main ContentRendered precedes splash close in both
fast/slow cases. RU/EN/ET, work-area bounds, responsive Dispatcher, repeated/racing
completion, fatal/cancel/shutdown, pre-show cancellation and application teardown pass.
One owned process exited normally; whole tree zero, pipes drained, Local mutex returned.
No DB connection/write, product startup or newly published package is inferred.

The first GUI run cad55b8e23ae407eb9883ffdd9c9aba3 failed an overstrict shutdown-reason
assertion after its other28 checks. WPF closed the window before Dispatcher shutdown;
the probe now checks actual cleanup and permits that unsolicited Cancelled signal.
No product failure is asserted from that test expectation.

Required next evidence belongs to B's actual startup/IPC wiring: new/forwarded/helper
admission, real cold/fast/slow SQL, missing/invalid config, recoverable/fatal error and
shutdown. Native150/200/multiple-monitor/paired legacy and future actual package
checks remain gates. Isolated synthetic main readiness is not product acceptance.
