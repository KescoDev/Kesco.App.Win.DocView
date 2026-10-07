# B-UI-02 — source/before/final comparison

Before is modern source20d71a3, not a legacy screenshot. Final is8febb38.
The [26-state matrix](comparison.csv) supplies matched actual client rectangles
and immutable image paths. Both captures use native96 DPI, current culture ru-RU,
unchanged Views/public controllers and synthetic dependencies. Window geometry is
explicitly preset by the host; it is not the application's constructor default.
Legacy source hashes are pinned in the evidence's legacy-source-fingerprints.json:
applicationcda8bc4, document librarycde6578, Win libraryc745f945. No matched legacy
binary, startup configuration, runtime DPI or pixel baseline is claimed.

| Area / legacy composition | Before | Final and retained differences |
| --- | --- | --- |
| PropertiesDBDocDialog, client594×376: requisites266×208 left; description313×70 above persons312×132 right; rights/protection/audit/actions below | Fixed240 top region clips date under long type/name; single-line checkbox and audit captions collide/truncate at unrelated columns | Top consumes available height; source70 description; checkbox wraps; requisites scroll independently with full wrapped name; separate audit columns ellipsize; command/status footer remains visible. Actual host client604×431. WPF paging, restricted placeholders, typed warnings and existing open/reload actions stay |
| Properties warning MessageForm inheritance and real number/country prompts | White background, larger typography, horizontal actions | Source local typography/background and wrapping actions; original choice/default/cancel behavior unchanged. Original typed prompts are retained, not replaced with an unrestricted MessageBox |
| DocUserListDialog, client292×273: caption, readonly employees, centered OK | Larger410×410 frame, right-aligned OK and large pager | Compact340×330 default; centered OK; existing100-row pager left. Matched stress client304×221, original rows/commands retained; long table cells keep existing horizontal navigation rather than fabricated employee disclosure |
| MenuList client296×200; bases Violet, results RoyalBlue | One-line long names need horizontal scroll | Bounded230 wrapped header within fixed296 popup; direction colors and actual children remain. Original horizontal navigation remains available for deeper levels; no creation/edit workflow simulated |
| LinkTypeDialog, client466×199: cards around basis-left/result-right roles, centered cancel | Result/basis order reversed, right cancel, larger typography | Source visual directions and centered cancel; actual persisted-date gate and logical child/Tab order unchanged. Host client484×441 for long synthetic cards; bounded card scroll and original decision only |
| SimilarDocsDialog, client608×342: heading/list, right filters, Merge/Leave/Cancel | Filters above list across left edge;90-wide arrows dominate footer | Right filters, compact28-wide pager, narrower default. Third type mode and columns remain from existing controller. Existing logical/visual Leave→Merge→Cancel ordering is retained and differs from source Merge→Leave→Cancel; no actions are hidden or recreated. Selection returns the separate Merge(2) decision without applying merge/save |
| Rule editor runtime/inherited ParamLv, source client466×440 | At stress minimum chooser ends exactly at vertical scrollbar; tight right edge | Eight-pixel reserved gap with all chooser horizontal bounds inside viewport. Actual client614×421. Original inherited disabled policy and native Name→Received→Sent→Save→Cancel→SenderId pass |
| Type picker empty/no-search-flags | Existing source-shaped groups, source-style horizontal list navigation | Same ready variants inspected. Original display-member binding/scroll navigation retained; attempted ineffective wrapping/removal of scroll was rejected and reverted |
| EmployeeBlock inline hints | Actual suggestions popup width driven by longest caption | Popup width bounded to existing input, actual synthetic candidate names visible. Separate owned popup HWND captured; existing public controller/input route and external chooser boundary stay |
| DateInterval/NumericInterval inheritance | Already source330×256 /330×207 | Literal date equality, date range and numeric equality inspected unchanged; no new interval behavior or widget |
| SearchDecision delete-rule/grant/membership/zero-results/unsupported XML review | White background and inconsistent typography | Local source background/typography and wrapping. Original callsite prompt text with synthetic rule count; real public unsupported XML review. Every native No closes without issuing the mutation/search |
| Catalog grant confirmation and review-only SourceSearch, source560×446 | Existing safe replacements/current read-only route | Source typography/long grant caption and compact actions; actual Confirm remains disabled in synthetic root context, native Cancel only. Review-only Search form inspected unchanged; no outer Find_ID/production SQL workflow claim |

Source runtime uses creator/editor HoverLinkLabel user-card routes and explicit
dd.MM.yyyy HH:mm:ss dates; the transferred View uses readonly display TextBlocks
and unchanged default bindings. **BUI-M01** in the handoff asks A/coordinator to
provide a supported card/date contract or retain that replacement. This task does
not authorize new handlers/bindings or deferred productive URLs.

Rejected initial images and setup/handshake failures are retained separately.
Initial working-tree candidates are not attributed to the final source; their
exact DLL/probe fingerprints are in rejected-initial-result.json. Final capture
is from a clean tracked8febb38 tree and normal exit0. All57 curated PNGs were
inspected, including SHA256-identical final copies of previously inspected pixels.
Nonclient PrintWindow black margins are retained as captured, not image edits.
