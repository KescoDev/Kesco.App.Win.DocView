# B-UI-04: native review evidence

64 actually viewed, original native PNGs: 31 before, 31 after, two historical
failure/preset pictures. Review only; exclude every PNG from integration/main.
No screenshot archive or embedded image container was created. Product assets
are unaffected. Exact bytes, capture attribution and inspection are in
[manifest.json](manifest.json); leases and finite-host results are in `receipts/`.

Before uses the private immutable Release binary snapshot built at
`62d0aedbedfde84e22dd644d295c617f6f82c392`. All `src` files are identical between
that source and assignment `4ad341e5e4eb07ecdfc803c47059d31c038ba671`.
The current checkout was dirty during these captures; the before DLLs were
copied before product changes and were not rebuilt from that dirty tree.
After uses product/tool commit `651c11c597447a40b71d83008df420515fe89bf0`, clean
tracked source, newly built Release DLLs. Each successful receipt retains
binary/tool hashes; earlier before receipts identify the apphost and source
hash, but do not retain the separate probe assembly hash. Do not equate a
stable apphost hash with identical compiled fixture code.

These are real assigned Views/controllers hosted with synthetic public ports,
not the normal application/SQL workflow. DPI is native96 throughout. There is
no matched legacy executable pair: **SOURCE_REFERENCE_ONLY**. Native detached
Popup/ContextMenu HWNDs were captured separately. Menu auto-sizing changes with
the font; owning client sizes/DPI and existing menu captions/predicates match.
The final after probe also asserts popup bounds inside the measured1920×1032
native working area. No DPI setting or image resizing was used.

Main18 and supplemental3 states complete normally before and after with zero
mutation calls. Picker/menu pictures capture a genuine window, but its closure
fails both before and after: **not a successful completed GUI scenario**.
The independent supervisor terminates/waits only its own tree; the after lease
receipt confirms no owned process at release. Original failures remain typed
and visible in [failures.json](receipts/failures.json), with full private logs
and partial captures retained in TEMP, outside Git.

SaveAs validation is an explicitly identified public-controller error preset;
the real empty-name Save button is disabled. QueryName validation uses native
Enter. The two `original-failures/` pictures are not final comparison pairs.

This snapshot is local only under the latest user AGENTS no-push rule. Pinned
GitHub review URLs in the final report remain unpublished until a subsequent
explicit user push instruction.
