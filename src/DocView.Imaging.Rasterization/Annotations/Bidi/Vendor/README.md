# Managed bidi core provenance

Imported from Topten Software RichTextKit, revision
`e28a3f583a0d9b2221baab25b730f3bc5a863d35`, on 2026-10-04.
[Upstream](https://github.com/toptensoftware/RichTextKit/tree/e28a3f583a0d9b2221baab25b730f3bc5a863d35/Topten.RichTextKit).
`upstream-manifest.txt` records SHA256 of each original UTF8 source after removal
of its BOM, before local adaptation. Original copyright and Apache-2.0 headers
remain in every source; full license/notice are in root `licenses/`.

Local changes: internal DocView namespace/types, nullable disabled for imported
code, CS1591 suppression for upstream helper contracts, normal repository
formatting. Removed the unused thread-local Bidi instance and BidiData overload.
XML `summary` and method-body comments were translated into Russian on
2026-10-19; original copyright/license headers and algorithm rule identifiers
were preserved.
No font, UI, native engine or RichTextKit package is imported. The algorithm
itself is unchanged. Future upgrades must review source diffs and rerun official
conformance and bounded performance acceptance, rather than just updating data.

DocView's wrapper owns a Bidi instance and its working arrays for one paragraph.
Never use these mutable buffers concurrently or retain document text globally.
See [layout assignment](../../../../../docs/features/annotation-text-layout-assignment.md)
and DIV-103 for the actual application contract and pending acceptance.

Official Unicode17 data embedded separately in `Assets/Unicode/`:

| File | SHA256 of original download |
| --- | --- |
| DerivedBidiClass-17.0.0.txt | 4867B4B7F0731ED1BFCD34CC6251211FF1542541FCE0734B6FBDA139EE80B3A4 |
| BidiBrackets-17.0.0.txt | DADBAF38A0D0246E5B805BF8725CB81B7C621F93D030595635F5BA2C2F179428 |

Unicode copyright headers are unchanged; root `licenses/Unicode-License.txt`
contains Unicode License V3. No runtime download or locale inference occurs.
