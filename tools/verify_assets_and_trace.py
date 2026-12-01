"""Verify exported PNG identity and measure an actual UI-triggered animation trace."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
provenance = json.loads((ROOT/'assets'/'provenance.json').read_text(encoding='utf-8'))
for frame in provenance['frames']:
    assert hashlib.sha256((ROOT/frame['path']).read_bytes()).hexdigest() == frame['sha256']
records = [json.loads(line) for line in (ROOT/'verification'/'interaction-trace.jsonl').read_text(encoding='utf-8').splitlines()]
start_index = next(i for i, r in enumerate(records) if r['type'] == 'action-start' and r['data']['action'] == 'wind')
start = records[start_index]['data']
end_index = next(i for i in range(start_index+1, len(records)) if records[i]['type'] == 'action-complete' and records[i]['data']['action'] == 'wind')
frames = [r['data'] for r in records[start_index:end_index] if r['type'] == 'frame' and r['data']['action'] == 'wind']
finish = records[end_index]['data']
assert [r['frame'] for r in frames] == [0, 1, 2, 3] * start['loops']
assert records[end_index+1]['data']['action'] == 'whiteIdle'
elapsed = [r['elapsed'] for r in frames] + [finish['elapsed']]
holds = [b-a for a, b in zip(elapsed, elapsed[1:])]
cycles = [frames[i+4]['elapsed']-frames[i]['elapsed'] for i in range(0, len(frames)-4, 4)]
late = [r['elapsed'] - r['scheduled'] for r in frames]
result = {
    'passed': True,
    'original_pngs_sha256_verified': len(provenance['frames']),
    'wind_loops': start['loops'],
    'source_sequence': [r['frame'] for r in frames],
    'expected_frame_seconds': 8/30,
    'observed_frame_hold_seconds': holds,
    'expected_cycle_seconds': 32/30,
    'observed_cycle_seconds': cycles,
    'expected_total_seconds': start['loops'] * 32/30,
    'observed_total_seconds': finish['elapsed'],
    'maximum_frame_presentation_lateness_ms': max(late)*1000,
    'returned_to_white_idle_after_full_loops': True,
}
assert abs(result['observed_total_seconds']-result['expected_total_seconds']) < .05
assert max(late) < .05
(ROOT/'verification'/'timing-report.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
print(json.dumps(result, indent=2))
