"""Collect bounded metadata-only evidence; never read or copy corpus/bitmap bytes."""
import argparse
import copy
import json
import statistics
import xml.etree.ElementTree as ET
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--artifacts', type=Path, required=True)
parser.add_argument('--tests', type=Path, required=True)
parser.add_argument('--output', type=Path, required=True)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)

def read(name):
    return json.loads((args.artifacts / name).read_text(encoding='utf-8-sig'))

def write(name, value):
    (args.output / name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')

def stats(values):
    return dict(Count=len(values), Mean=statistics.mean(values), Median=statistics.median(values),
                Minimum=min(values), Maximum=max(values), SampleStdDev=statistics.stdev(values) if len(values) > 1 else 0)

benchmark = {}
for case in ('tif', 'pdf', 'tif1000', 'pdf1000'):
    pair = {version: read(f'a62-final-{version}-{case}.json') for version in ('before', 'after')}
    assert all(len(data['Repetitions']) == 5 for data in pair.values())
    for before, after in zip(pair['before']['Repetitions'], pair['after']['Repetitions']):
        assert len(before['Operations']) == len(after['Operations'])
        for old, new in zip(before['Operations'], after['Operations']):
            assert (old['Operation'], old['Width'], old['Height'], old['PixelDigest']) == (new['Operation'], new['Width'], new['Height'], new['PixelDigest'])
        assert after['SourceOpens'] == 1 and after['SourceReadBytes'] == pair['after']['Bytes'] and after['SourceBytesAfterClose'] == 0
    result = dict(Format=pair['after']['Format'], Pages=pair['after']['Pages'], Bytes=pair['after']['Bytes'], PixelParity=True)
    for version, data in pair.items():
        operations = dict.fromkeys(row['Operation'] for row in data['Repetitions'][0]['Operations'])
        grouped = {operation: stats([sum(row['Milliseconds'] for row in run['Operations'] if row['Operation'] == operation)
                                    for run in data['Repetitions']]) for operation in operations}
        result[version] = dict(OperationMillisecondsPerRepetition=grouped,
            SteadyMilliseconds=stats([sum(row['Milliseconds'] for row in run['Operations'][1:]) for run in data['Repetitions']]),
            ParentManagedAllocatedBytes=stats([sum(row['AllocatedBytes'] for row in run['Operations']) for run in data['Repetitions']]),
            CloseMilliseconds=stats([run['CloseMilliseconds'] for run in data['Repetitions']]),
            MaximumParentPrivateBytes=max(run['PeakParentPrivateBytes'] for run in data['Repetitions']),
            MaximumWorkersPrivateBytes=max(run['PeakDecoderPrivateBytes'] for run in data['Repetitions']),
            MaximumSourceReservationBytes=max((run['PeakSourceBytes'] or 0) for run in data['Repetitions']),
            SourceOpens=[run['SourceOpens'] for run in data['Repetitions']],
            SourceReadBytes=[run['SourceReadBytes'] for run in data['Repetitions']])
        sanitized = copy.deepcopy(data)
        for repetition in sanitized['Repetitions']:
            for operation in repetition['Operations']:
                operation.pop('PixelDigest')
        sanitized['PixelParityAgainstOtherVersion'] = True
        write(f'benchmark-{version}-{case}.json', sanitized)
    result['SteadyMedianChangePercent'] = (result['after']['SteadyMilliseconds']['Median'] / result['before']['SteadyMilliseconds']['Median'] - 1) * 100
    benchmark[case] = result
write('benchmarks.json', dict(Cases=benchmark, Repetitions=5, FullPageCache=False, Backend='Native',
    ConfiguredTotalSourceMiB=1536, ConfiguredSingleSourceMiB=1024,
    OperatingSystemCache='Uncontrolled; no cold-cache claim', BaselineSourceIoCounters='Unavailable, not measured zero',
    Grouping='Sums per repetition: sequential4/random3/rotation4/thumbnail8; other operations1; five observations per group'))

windows = {}
for case in ('tif1000', 'pdf1000'):
    pair = {version: [read(f'a62-window-final-v2-{version}-{case}-{index}.json') for index in range(5)] for version in ('before', 'after')}
    for before, after in zip(pair['before'], pair['after']):
        assert before['Result'] == after['Result'] == 0 and before['PixelDigests'] == after['PixelDigests']
        assert after['SourceOpens'] == 1 and after['SourceBytesAfterClose'] == 0
    windows[case] = dict(Pages=1000, PixelParity=True)
    for version, runs in pair.items():
        windows[case][version] = dict(Timings={key: stats([run['Timings'][key] for run in runs]) for key in runs[0]['Timings']},
            SourceOpens=[run['SourceOpens'] for run in runs], SourceReadBytes=[run['SourceReadBytes'] for run in runs],
            SourceBytesAfterClose=[run['SourceBytesAfterClose'] for run in runs],
            ParentManagedAllocatedBytes=stats([run['ManagedAllocatedBytes'] for run in runs]),
            ExplicitPageSelectionRecoveredFrameCount=sum(run['ExplicitPageSelectionRecoveredFrame'] for run in runs))
write('window-benchmarks.json', dict(Cases=windows, Repetitions=5, Backend='Native', FullPageCache=False,
    Scope='Actual main and CtrlW plus explicit page1 selection in both versions; UI-thread frame ready, not paint latency; initial excludes shell construction; OS cache uncontrolled',
    BaselineCaveat='Natural PDF1000 initial frame cancellation observed separately; explicit selector recovery counts are preserved, not reported as natural-open PASS'))

gui = [read(f'a62-gui-final-{format}-{cache}/result.json') for format in ('TIF', 'PDF') for cache in ('False', 'True')]
assert all(run['Result'] == 0 and run['StandReleased'] and run['SourceOpenCount'] == 1 and run['ReservedBytes'] == 0 and run['SourceCacheFilesCreated'] == 0 for run in gui)
write('gui.json', gui)
parity = read('a62-parity-final.json')
assert parity['PixelGeometryLayerParity'] and parity['SourcesUnchanged'] and parity['SourceCacheFilesCreated'] == 0
write('parity.json', parity)
limits = read('a62-limits.json')
for row in limits['Results']:
    assert row['ReservedBytes'] == 0
    assert row['SourceReadBytes'] == (0 if row['Mode'] == 'DefaultRefusal' else row['Bytes'])
write('limits.json', limits)

tests = []
names = {'Native': set(), 'Managed': set()}
for filename, backend in (('a62-native-final.trx', 'Native'), ('a62-native-source-final.trx', 'Native'),
                          ('a62-managed-final.trx', 'Managed'), ('a62-managed-source-final.trx', 'Managed'),
                          ('a62-architecture.trx', 'Native'), ('a62-refresh-final.trx', 'Native'),
                          ('a62-managed-refresh-final.trx', 'Managed'), ('a62-native-final-source.trx', 'Native'),
                          ('a62-managed-final-source.trx', 'Managed')):
    root = ET.parse(args.tests / filename).getroot()
    counters = root.find('.//{*}Counters').attrib
    assert int(counters['failed']) == 0 and int(counters['passed']) == int(counters['executed'])
    cases = {row.attrib['testName'] for row in root.findall('.//{*}UnitTestResult')}
    names[backend].update(cases)
    tests.append(dict(File=filename, Backend=backend, Counters=counters, CaseCount=len(cases)))
write('tests.json', dict(Runs=tests, UniqueCases={backend: len(cases) for backend, cases in names.items()},
    Caveat='Native-only assertions inside guarded Managed cases are not executed; PASS does not assert all Native recovery capabilities on Managed'))
natural = [read(f'a62-window-natural-final-{case}-{index}.json') for case in ('tif1000', 'pdf1000') for index in range(5)]
assert all(run['Result'] == 0 and run['NaturalOpen'] and not run['ExplicitPageSelectionRecoveredFrame']
           and run['SourceOpens'] == 1 and run['SourceBytesAfterClose'] == 0 for run in natural)
for run in natural:
    run.pop('PixelDigests', None)
write('natural-open.json', dict(Runs=natural, Scope='Final product, natural main+CtrlW opening without explicit page1 recovery; five per format'))
print(json.dumps(dict(Tests={key: len(value) for key, value in names.items()}, CorpusFiles=parity['Files'],
    CorpusPages=parity['Pages'], CorpusChecks=parity['Checks'], GuiRuns=len(gui), WindowPerformanceRuns=20,
    RendererPerformanceRuns=40, AllControlsPassed=True), ensure_ascii=False))
