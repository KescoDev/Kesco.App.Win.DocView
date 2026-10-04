# Unicode 17 bidi conformance fixtures

Unmodified official UTF-8 files, losslessly gzip-compressed to keep the full
offline corpus small. No network or generation occurs during builds/tests.
Copyright 2025 Unicode, Inc.; [Unicode license](../../../../../licenses/Unicode-License.txt).

| Original source | SHA-256 of decompressed bytes |
| --- | --- |
| https://www.unicode.org/Public/17.0.0/ucd/BidiTest.txt | `888BDFC8090652272D1F859CDB00AE659E2DC6C26740BE61EF1D03998A687620` |
| https://www.unicode.org/Public/17.0.0/ucd/BidiCharacterTest.txt | `A3E6E905AB5AFBE318A96DF5401D0372A04CD73EF139AB5E3CF0AE241C255488` |

Retrieved 2026-10-04. `AnnotationBidiConformanceTests` checks integrity, all supplied
paragraph modes, resolved levels and L2 visual order (excluding X9-removed values).
This validates the managed bidi core and shipped character-property mapping;
it does not establish glyph shaping, font fidelity or rendered-pixel parity.
