"""Collect finite synthetic-stand metadata; do not read image/document bytes."""
import argparse
import json
import re
import statistics
from pathlib import Path
import xml.etree.ElementTree as ET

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
                Minimum=min(values), Maximum=max(values), PopulationStdDev=statistics.pstdev(values))

paired = {version: [read(f'a63-quiet-{version}-pdf1000-{index}.json') for index in range(5)]
          for version in ('before', 'reviewed', 'final')}
for index in range(5):
    before, reviewed, final = (paired[version][index] for version in paired)
    assert before['PixelDigests'] == reviewed['PixelDigests'] == final['PixelDigests']
    assert all(run['Result'] == 0 and not run['NaturalOpen'] for run in (before, reviewed, final))
    assert final['SourceOpens'] == 1 and final['SourceReadBytes'] == 50829781 and final['SourceBytesAfterClose'] == 0

summary = {}
for version, runs in paired.items():
    summary[version] = dict(Timings={key: stats([run['Timings'][key] for run in runs]) for key in runs[0]['Timings']},
                           ExplicitPageSelectionRecoveredFrameCount=sum(run['ExplicitPageSelectionRecoveredFrame'] for run in runs))
    for run in runs:
        run.pop('PixelDigests')
    write(f'paired-{version}.json', runs)
write('performance.json', dict(Cases=summary, Repetitions=5, PixelsEqual=True, FullPageCache=False, Backend='Native',
    Scope='Same source helper, interleaved before/reviewed/final; actual main+CtrlW, explicit page1 in each; normal apphost workers, no env overrides; OS cache uncontrolled; frame-ready not paint',
    R63_02='OPEN: historical 124.9ms regression not reproduced; no causal fix claimed'))

gui = [read(f'a63-natural-final-{case}.json') for case in ('tif1000', 'pdf1000')]
gui += [read(f'a63-mismatch-final-{case}-{declared}.json') for case in ('tif1000', 'pdf1000') for declared in (1, 1007)]
for run in gui:
    assert run['Result'] == 0 and run['NaturalOpen'] and not run['ExplicitPageSelectionRecoveredFrame']
    assert run['SourceOpens'] == 1 and run['SourceBytesAfterClose'] == 0
    run.pop('PixelDigests')
assert all(run['MetadataMismatchNotices'] > 0 for run in gui[2:])
write('gui.json', gui)

heavy = read('a63-heavy-default.json')
assert heavy['Success'] and heavy['Options']['ConfigurationSource'] == 'defaults'
assert heavy['PeakBytes'] == heavy['SourceReadBytes'] == 2045237296 and heavy['ReservedBytes'] == 0
assert heavy['SourceOpenCount'] == 3 and heavy['ReleasedSnapshots'] == 3
write('heavy-memory.json', heavy)
write('test-isolation.json', read('a63-notice-test-isolation.json'))

number = r'([0-9.]+)'
patterns = {
    'SetupMs': r'Page setup completed: generation 2, page 499, elapsed ' + number,
    'ProviderMs': r'Page provider timing: generation 2, page 499, elapsed ' + number,
    'UiApplyMs': r'Page UI applied: generation 2, page 499, apply ' + number,
    'GateMs': r'Decoder transport timing: image 1, page 499, purpose Page, .*?gate ' + number,
    'SourceViewMs': r'PDF source pipeline image 1, page 499, purpose Page, .*?source view ' + number,
    'ValidationMs': r'PDF source pipeline image 1, page 499, purpose Page, .*?validation ' + number,
    'WorkerRenderMs': r'PDF source pipeline image 1, page 499, purpose Page, .*?worker render ' + number,
}
phases = {key: [] for key in patterns}
for index in range(5):
    trace = (args.artifacts / f'a63-quiet-final-pdf1000-{index}.json.trace.txt').read_text(encoding='utf-8-sig')
    for key, pattern in patterns.items():
        found = re.search(pattern, trace)
        assert found, key
        phases[key].append(float(found.group(1)))
write('pdf-phases.json', dict(ChildRandomPage={key: stats(values) for key, values in phases.items()},
    Units='milliseconds; inclusive/overlapping intervals, do not sum',
    CallbackBytes='Copies from the shared snapshot into PDFium; not additional archive source reads'))

suites = []
for file in ('a63-final-native.trx', 'a63-final-managed.trx', 'a63-final-isolation-architecture.trx'):
    root = ET.parse(args.tests / file).getroot()
    counters = root.find('.//{*}Counters').attrib
    assert int(counters['failed']) == 0 and counters['passed'] == counters['executed']
    suites.append(dict(File=file, Counters=counters))
write('tests.json', dict(Suites=suites, Note='188 cases per backend plus 4 architecture checks and one Native isolation recheck; Managed Native-only guards are not capability parity'))
print(json.dumps(dict(PairedRuns=15, ActualGuiRuns=len(gui), SourcePeakBytes=heavy['PeakBytes'],
                      Tests='188 Native + 188 Managed + 4 architecture; 1 Native isolation recheck', Controls='PASS'), ensure_ascii=False))
