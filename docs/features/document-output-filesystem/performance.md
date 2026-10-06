# B14.03: воспроизводимый streaming замер

Выполнено 06.10.2026 на VM: Windows NT 10.0.26100.0, fixed local NTFS,
.NET 10.0.12, Release. Publisher buffer 65,536 bytes, один lease в bulk case,
staging reservation ограничена размером fixture, финальные resource counters нулевые.
Синтетические fixture генерируются chunk-wise до замера; source/published SHA256
сравниваются потоково после него. Никакого corpus/document content в Git нет.

Reproducer (из корня checkout, после Release build):

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category=Performance' -v:q --logger 'console;verbosity=detailed'
```

`tests/DocView.Tests/DocumentOutput/OutputPerformanceTests.cs`: 2 discovered/executed,
2 PASS, 0 FAIL/SKIP. Первый test последовательно выполняет **три** размера,
второй — cancellation cleanup и concurrent collision. Zero tests не принято за PASS.
На диске VM перед запуском было ~23 GiB свободно; 1 GiB также выполнен.
Temporary root уникальный, после тестов удаляется только свой root, не Git files.

## Фактические числа

| Finished file | Execute/cleanup, ms | MiB/s | Reopen/hash verify, ms | Managed allocations, bytes | Sampled managed peak increase, bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| 32 MiB | 71.5859 | 447.0154 | 67.7550 | 128,048 | 147,568 |
| 512 MiB | 1,761.3152 | 290.6919 | 1,034.2870 | 782,440 | 797,216 |
| 1 GiB | 2,752.3499 | 372.0457 | 2,048.3878 | 1,357,872 | 1,378,944 |

| Finished file | Managed baseline / sampled peak, bytes | Working set baseline / sampled peak, bytes | Private bytes baseline / sampled peak | Process lifetime peak working set |
| --- | --- | --- | --- | --- |
| 32 MiB | 16,503,424 / 16,650,992 | 99,934,208 / 99,934,208 | 44,466,176 / 44,466,176 | 99,942,400 |
| 512 MiB | 16,675,128 / 17,472,344 | 96,178,176 / 102,670,336 | 40,079,360 / 44,445,696 | 102,670,336 |
| 1 GiB | 16,690,752 / 18,069,696 | 102,785,024 / 104,288,256 | 44,584,960 / 45,961,216 | 104,292,352 |

Heap измеряется GC.GetTotalMemory(false), allocation — GC.GetTotalAllocatedBytes(true)
до/после. Owned sampler каждые 25 ms измеряет managed/WorkingSet64/PrivateMemorySize64,
дополнительно сохраняется Process.PeakWorkingSet64. Sampler отменяется и await в finally,
не остаётся фоновой задачей. Baseline после fixture generation и full GC; sampling,
workflow/async infrastructure включены в allocation. Reopen/hashing — отдельная длительность.

Не выдаём GetTotalMemory за единственный peak: процессные метрики также сняты.
Sampling может пропустить краткие пики, lifetime peak отражает весь test process,
не исключительно один bulk call. Нет заявления о жёстком RSS maximum всех native
компонентов DocView. VM page cache прогрет подготовкой fixture; это не cold-storage
throughput benchmark и не гарантия production скорости. Нельзя интерпретировать
disk staging reservation (32/512/1024 MiB) как managed allocation.

Managed peak delta 1 GiB ~1.315 MiB, allocation ~1.295 MiB; нет byte buffer размера
файла. Allocation растёт с числом async chunks/jobs и sampling, но не приближается
к whole-file buffer. Tests используют broad memory bound для больших fixtures,
а не flaky абсолютный throughput threshold; также проверяют exact content hash,
один lease и отсутствие оставшихся staging/jobs/resources после completion.

## Отмена и конкуренция

- Fixture 512 MiB, детерминированная отмена после 1,048,576 записанных bytes:
  cancel-to-cleanup **26.6664 ms**, final files 0. Registrations=1 (owned lifetime
  ещё открыт), ActiveLeases/ReservedStagingBytes/AdmittedJobs/StagingFiles/UncertainCommits=0.
- Два concurrent writers по 32 MiB в один destination, forced initial collision
  barrier: **119.5469 ms**, total64 MiB, **535.3547 MiB/s**, final guard reads=3.
  Два distinct names/content hash, final resource counters 0, registration owned=1.
- Отдельный quick regression использует четыре independent publishers/workflows
  с deterministic barrier и проверяет отсутствие overwrite/content loss.
- Десять повторяющихся cancel + cleanup failure/recovery в quick suite проверяют
  bounded один retained lease/4096 staging bytes и нулевые ресурсы между attempts.

Без реального UNC/SMB/cloud share, SQL, TIFF/PDF rendering/marks, GUI или power-loss
recovery. Их fidelity/performance остаются production gates. Disk-full/access-denied/
locked mid-copy в faults — injection, не физическое заполнение диска VM.
