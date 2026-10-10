# HTML print-template decision packet

Status **DECISION_REQUIRED / EXTERNAL_GATE**. This packet does not activate IE POC, change origins or claim print parity.

Exact legacy source: `DocControl.cs:5216–5324` in legacy `cda8bc4eb27e7c72189ed40781b1d10cbebf1537` (hash in this package inventory). Existing native Report2005 path and current browser policies remain unchanged.

| Contract | Original behavior | Present implementation / missing input |
| --- | --- | --- |
| Template identity | Original fn_ПечатныеФормы fields: name, form ID, URL, type, paper size; document ID supplied by captured selected document | SqlElectronicFormPrintReader / ElectronicFormPrintFacts and selected template already preserve this. No image or invented server-version surrogate |
| Type routing | Types0/2/3 use HTML; type1 starting lowercase `http` also HTML; other type1 is Report2005 | Portable ElectronicFormPrintPolicy preserves selection/routing. HTML producer stays unavailable rather than calling Report on HTML |
| URL | Original PrintUrl inserts `docviewprint=<doc>` and `docviewtypeid=<form>`, then original trailing `=` document placeholder or `&id=<doc>` | Portable checked original parameters exist; conflicting IDs/duplicate parameters and untrusted origins refuse. Explicit allowed origin/real template URL is required |
| Orientation | Type2 portrait, type3 landscape. Type0/http-type1 uses **non-full** PrintUrl plus `&orientation=1`, DefaultCredentials, Encoding.Default; `landscape` response selects3, otherwise2; read failure logs and falls back portrait | Typed Auto contract exists. An approved probe's auth/encoding/error policy is needed; choosing silent portrait on failure would require explicit compatibility decision |
| Rendering/print template | Owned ExtendedBrowserControl navigation; DocumentCompleted; `.Print(selectedPrinter, ShowHelpString + printtemplate[landscape].html + ?numcopies=...)` | Actual printtemplate/landscape HTML assets and their COM/script/page-setup behavior are not in available legacy checkout. Missing source is specific; ShowHelpString URL cannot be invented |
| Credentials/session | Orientation WebClient uses Windows DefaultCredentials; browser behavior depends on original zone/session/IWA and template navigation | Need approved real endpoint, authenticated principal, Kerberos/NTLM/SPN/prompt/cookie requirements; never send credentials to a newly invented origin |
| Media and copies | Original selected printer/paper/copies plus template orientation. Browser-specific layout/font/scale/margin behavior | Need authoritative raster/page/settings receipt and cancellation/parent-exit/cleanup contract to feed existing print preparation; printer/UDC remain deferred independently |

Current source gates: [ADR0011](../../adr/0011-temporary-legacy-ie-adapter.md) records blocked MSHTML navigation/resource policy; the runtime POC did not establish safe resource admission (foreign script/CSS/image/XHR requests occurred). Its sample runtime success is not HTML print readiness. Existing Chromium is default for supported forms/selectors; neither its navigation support nor controlled browser load proves legacy `printtemplate.html` semantics or pagination parity.

Options:

1. **Keep HTML unavailable now (recommended)**. Use supported Report2005 only when actual source template/endpoint passes its existing policy. No new browser/device/SQL work; actual print need remains visible.
2. Source-backed isolated MSHTML compatibility project: obtain exact print-template assets, approve origins/auth/resource policy, fix closed navigation gate, define finite render receipt and validate layout against legacy. Requires separate browser-owner/coordinator work and test-domain acceptance; cannot activate the POC as a shortcut.
3. Explicit Chromium rendition contract: define approved renderer/runtime/version/resources, credentials/session, orientation probe and media/page receipt, then document and accept layout differences against legacy. Avoid remote debug/eval/general browser commands. New dependency/download/deployment changes require their own scoped decision, not this branch.

Decision inputs: original two print-template files/served bodies with hashes; approved endpoint+origins; actual orientation responses and failure semantics; credentials/zone contract; representative expected pages/media/margins/fonts/copies; renderer owner and structured error/receipt/cancellation protocol. Actual device tests remain USER_DEFERRED after any renderer implementation.
