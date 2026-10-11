# A-IMAGE-CORRECTIONS-02 implementation decisions

Source authority: revision41 task and B's immutable `7f8173bd` resize/diagnostic proposals. Product baseline `fc7334fe`; coordinator assignment `d022e834`. These are hypotheses until targeted runtime evidence confirms them.

Resize: editor thumbnail splitter uses WPF preview; Escape explicitly cancels its drag before the enclosing editor consumes Escape. Custom workspace Thumb keeps its original track lengths and a bounded desired displacement, moves only a lightweight visual indicator while captured, then applies tracks once on successful release. Cancel, unload and capture loss restore its own state. Keyboard changes retain existing increments/clamps and commit immediately. No input semantics are changed for the profiler.

Window frame gestures will use owned HwndSource move/size hooks. A per-view inherited resize flag suppresses new geometry-driven viewport requests and freezes thumbnail column changes until release. Existing decoding and unrelated revision/rights notifications are not globally paused. Maximize, keyboard, DPI and UIA changes use bounded post-layout coalescing. Measurements must distinguish observed viewport publications from actual downstream decode calls.

Print: missing selected queue is currently an explicit Unavailable refusal before chooser creation. This does not establish the cause of B's thirty failures. Add closed typed reason/correlation to the existing error path, retain rights/configuration refusal, and show preparation/cancel independently from physical submission. No fake printer, permission grant or physical print is authorized.

Telemetry: direct-call intervals may include library-owned file callbacks and are wall occupancy, not exclusive codec CPU. Cross-process/action attribution is UNKNOWN unless an explicit request correlation and validated monotonic clock domain exist. Editing header forwarding will use the existing bounded diagnostics path. Full benchmark and runner changes remain B-owned.

Evidence remains outside TEMP; no foreign cleanup, cache activation, SQL pattern/schema changes or protected host edits.

The actual correction-package corpus capture exposed interval truncation on every TIFF request: 49–274 completed API calls versus a 32-interval header budget. Retain the interval cap and honest dropped count, but additionally accumulate the union of all selected API wall intervals in the existing stage projection. This makes selected API occupancy measurable even when individual intervals are omitted. It does not make individual interval capture complete, measure PDFium, establish whole-GUI coverage or remove callback IO from the interval.
