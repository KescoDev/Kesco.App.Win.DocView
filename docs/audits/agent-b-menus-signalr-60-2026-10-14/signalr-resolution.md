# Disappearing form: x64 Silver4JS interop crash, x86 delivery

14 October 2026. User reported: «проблема кстати решилась с 32 битным LegacyHost». Classification: **USER_REPORTED_PASS for the reported disappearing-form scenario using the delivered x86 host**. This is separate from synthetic transport tests and from broad browser/SQL acceptance.

## First fault and cause

Fresh production dump from `signalr-native-20261014-130018-bd855aac/host-5404`, `DocView.Browser.LegacyHost.exe_261014_130044.dmp`; SHA256 `82A1FAD3FD09A905096015E4C3FC1749FD6D8C1DEA99F0FDC1E71C19C24A36E5`. Process 5404 was x64. Exception C0000005 reads address `00000000b93b2eb0`; first-fault stack:

```
KERNELBASE!MultiByteToWideChar+0x720
coreclr_7ffd78bc0000!StringObject::StringInitCharHelper+0xa4
coreclr_7ffd78bc0000!COMString::StringInitCharPtrPartial+0x126
mscorlib_ni+0x3e5988
```

The CLR module is Silverlight 5.1.50918.0. Stack memory at `000000ac4bb7b484` holds the full pointer `0000023db93b2eb0`; `!address` confirms MEM_COMMIT/PAGE_READWRITE. The fault address equals its truncated low 32 bits.

The deployed Silver4JS.Lib.dll was recovered from XAP bytes in the dump (no source repository supplied). DLL SHA256 `21622C5F36E86EAEA31AF8954073843E5FD7926B45DC89D8135641B43D57A3B8`. Inspection of ScriptAccessor.GetClientComputerName / GETCLIENTNAME shows WTSQuerySessionInformationA declares its output buffer as `ref uint ppBuffer`, then converts that uint to IntPtr for Marshal.PtrToStringAnsi. The native API requires a pointer-to-pointer output. In an x64 process an eight-byte pointer is written into a four-byte destination; conversion subsequently loses its upper bits. The matching dump values and user x86 result support this cause.

The native contract is documented by Microsoft: [WTSQuerySessionInformationA](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsquerysessioninformationa); allocated output is released with [WTSFreeMemory](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsfreememory). No recovered private binary/source or raw dump is committed.

Silver4JS bridges webpage requests to the desktop application. Its unmanaged interop fault terminates the containing browser process, which explains loss of the displayed form. The evidence does not identify a SignalR transport error as the cause. Silver4JS remains enabled; no page URL, backend, OS-wide browser setting or server XAP was changed.

## Delivered fix

- Optional `DocViewLegacyHostArchitecture=x86` build property, default x64 preserved. Early architecture/RID evaluation prevents mixed restore assets; mismatched RID/PlatformTarget rejected.
- Existing main application and ImagingWorker remain x64. Mixed package carries x64 shared Runtime plus a self-contained x86 LegacyBrowserHost with its own x86 runtime. One runtime binary set cannot serve both architectures.
- Release builds for x86/x64 passed; host PE machine values checked (I386/AMD64). Published x86 apphost/coreclr/hostfxr/hostpolicy checked. Managed invalid-argument startup probe passed; Native TIFF worker verification passed.
- Package source/helper pin: `a7edd2061658dfda06d8e97cc48be99c59a68a1a`, tree `c10ad5e13428dac8efc9b8882d8b59e7b9f1a3a8`.
- Delivery: `C:/docView_migration/publish/DocView-Native-LegacyHost-x86-20261014.zip`.
- ZIP SHA256: `B5B2EBB12C0BD64F55F9A266A6697EE72C681F5116C966879D52955A49AF39E4`; 830 manifest files verified.
- Helper: `tools/validation/signalr-60/Publish-LegacyHostX86.ps1`; architecture instructions: `src/DocView.Browser.LegacyHost/README.md`.
- Native TIFF; ImagingWorker + LegacyBrowserHost; no BrowserHost/DeploymentProbe/deployment; Legacy UI default. User requested x86 publication explicitly. Menu changes made subsequently are not in this immutable delivery.

## Acceptance limits

Actual user environment confirms the reported problem is resolved with x86. Local build/startup verification does not independently reproduce production Silverlight; no claim of a complete transport/reconnect/cross-browser matrix. The binary's faulty declaration is not repaired in place: x86 is the compatibility fix for this deployed control. Broad live SQL acceptance and unrelated historical dispatcher/foreground gates are unaffected.
