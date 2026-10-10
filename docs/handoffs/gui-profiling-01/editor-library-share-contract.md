# Editor pure-library activity contract

Requested additive handoff to coordinator/product owner A; B does not edit product source. This capture is **not available in the current pinned package**. Inclusive WorkerRoundtrip durations must not be relabelled pure codec time.

An optional private `codec-intervals.json` beside each run's `steps.json` has:

```json
{
  "Contract": "DOCVIEW-CODEC-INTERVALS-v1",
  "Clock": "WindowsQPC",
  "Frequency": 10000000,
  "Operations": [{
    "Action": "editor-open",
    "Document": "authorized-fixture-id",
    "StartTicks": 123456,
    "Complete": true,
    "DroppedEvents": 0,
    "Spans": [{
      "Library": "PDFium",
      "StartTicks": 123500,
      "EndTicks": 123900,
      "Outcome": "Success"
    }]
  }]
}
```

Frequency above is illustrative; emit the actual `Stopwatch.Frequency`. Use the same Windows QPC clock across runner/main/worker, explicitly validated for the capture. Do not infer intervals from UTC timestamps or different clocks. Exact action start ticks identify the runner operation and must be propagated by a declared correlation mechanism; timing proximity alone cannot establish ownership. `Document` is a safe fixture identifier, never a title/path/connection string.

Capture only direct calls to PDFium, LibTiff.NET, Core or explicitly labelled OtherImageLibrary. Exclude wrapper SQL/file access, IPC, admission/queue wait and application continuation. Correlate nested/parallel calls to the originating action. `Complete=true` with an empty Spans array means **proven no library calls**, not missing instrumentation. Missing correlation, dropped events, incomplete async/worker lifetime, failed calls or incompatible clocks leave the share UNKNOWN. Retain failed evidence privately rather than treating it as zero.

The exporter clips each direct-call interval to the action, unions overlaps and divides covered ticks by action ticks. This is **wall-clock library activity occupancy**, not codec CPU utilization, exclusive time per library or a critical-path decomposition. Concurrent UI/SQL can overlap library activity. Remaining wall time therefore includes application/WPF/SQL/SMB/IPC/queues/observer overhead; exact WPF contribution needs separate Dispatcher/layout spans.

Outputs preserve three individual percentages and arithmetic mean of three percentages; mean durations are separate columns. Do not substitute ratio of summed durations for the requested arithmetic mean of individual shares. No complete set of three means blank mean fields.

Also requested: log the typed refusal issue/code for editor print preparation. The current command journal exposes DeliveryRefusalException but does not establish whether admission, configuration or permissions caused it; B must not invent that cause.
