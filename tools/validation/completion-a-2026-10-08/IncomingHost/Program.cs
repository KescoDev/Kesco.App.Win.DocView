using DocView.Infrastructure;

// Dedicated asynchronous console helper; no WPF startup or blocking wait on a desktop dispatcher.
if (args.Length != 3 || args[0] != "--native-incoming-worker") return 2;
try { return await IncomingFileWorker.RunAsync(args[1], args[2]); }
catch { return 1; } // Parent receives typed pipe/exit failure; raw paths and dependency messages never enter logs.
