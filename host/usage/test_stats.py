import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location('stats', Path(__file__).with_name('server.py'))
stats = importlib.util.module_from_spec(spec)
spec.loader.exec_module(stats)


class UsageTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.root = Path(self.folder.name)
        self.store = stats.Store(self.root / 'usage.db')
        self.log = self.root / 'proxy.log'

    def tearDown(self):
        self.folder.cleanup()

    def event(self, **changes):
        raw = dict(timestamp='2026-09-23T01:37:00Z', request_id='73b13dc9', model='test-model', provider='codex',
                   endpoint='POST /v1/responses', latency_ms=6000, failed=False,
                   tokens=dict(input_tokens=100, output_tokens=20, cached_tokens=80, reasoning_tokens=10, total_tokens=120),
                   api_key='secret-not-to-save', source='private@example.com', response_headers={'Authorization': ['secret']})
        raw.update(changes)
        return stats.normalize(raw)

    def line(self, when='2026-09-23 09:37:06', rid='73b13dc9'):
        return f'[{when}] [{rid}] [info ] [gin_logger.go:97] 200 | 6s | 192.0.2.20 | POST    "/v1/responses"\n'

    def test_log_and_queue_merge_in_either_order_and_dedupe(self):
        self.log.write_text(self.line(), encoding='utf-8')
        self.store.import_log(self.log)
        self.store.ingest([self.event(), self.event()])
        self.store.import_log(self.log)
        s = self.store.report('2026-09-23', '2026-09-23')['summary']
        self.assertEqual((s['requests'], s['known'], s['total_tokens']), (1, 1, 120))
        second = self.event(request_id='next-id', timestamp='2026-09-23T02:00:00Z')
        self.store.ingest([second])
        with self.log.open('a', encoding='utf-8') as f:
            f.write(self.line('2026-09-23 10:00:06', 'next-id'))
        self.store.import_log(self.log)
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['requests'], 2)

    def test_midnight_uses_completion_and_missing_tokens_stay_unknown(self):
        event = self.event(timestamp='2026-09-22T15:59:59Z', latency_ms=2000)
        self.store.ingest([event])
        self.log.write_text(self.line('2026-09-23 00:00:01'), encoding='utf-8')
        self.store.import_log(self.log)
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['requests'], 1)
        self.assertEqual(self.store.report('2026-09-22', '2026-09-22')['summary']['requests'], 0)
        self.store.ingest([self.event(request_id='unknown', tokens={})])
        s = self.store.report('2026-09-23', '2026-09-23')['summary']
        self.assertEqual((s['requests'], s['known']), (2, 1))

    def test_log_truncation_partial_line_and_idempotent_restart(self):
        self.log.write_text(self.line()+self.line('2026-09-23 10:00:00', 'second')[:-1], encoding='utf-8')
        self.store.import_log(self.log)
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['requests'], 1)
        with self.log.open('a') as f:
            f.write('\n')
        self.store.import_log(self.log)
        self.log.write_text(self.line('2026-09-23 11:00:00', 'third'), encoding='utf-8')
        self.store.import_log(self.log)
        self.store.import_log(self.log)
        reopened = stats.Store(self.root / 'usage.db')
        self.assertEqual(reopened.report('2026-09-23', '2026-09-23')['summary']['requests'], 3)

    def test_clients_cover_full_date_range_with_missing_ips_and_tokens(self):
        lines = [self.line(rid=f'log-{i}') for i in range(31)]
        lines.append(self.line(rid='other-ip').replace('192.0.2.20', '::1'))
        lines.append(self.line(when='2026-09-24 09:37:06', rid='next-day'))
        self.log.write_text(''.join(lines), encoding='utf-8')
        self.store.import_log(self.log)
        self.store.ingest([self.event(request_id='log-0'), self.event(request_id='no-ip')])

        report = self.store.report('2026-09-23', '2026-09-23')
        clients = {c['ip']: c for c in report['clients']}
        self.assertEqual(len(report['recent']), 30)
        self.assertEqual(clients['192.0.2.20'], dict(ip='192.0.2.20', requests=31,
                         known=1, input_tokens=100, output_tokens=20, total_tokens=120))
        self.assertEqual(clients['::1']['known'], 0)
        self.assertEqual(clients[None]['total_tokens'], 120)
        for field in ('requests', 'known', 'input_tokens', 'output_tokens', 'total_tokens'):
            self.assertEqual(sum(c[field] for c in clients.values()), report['summary'][field])
        self.assertEqual(self.store.report('2026-09-22', '2026-09-22')['clients'], [])

    def test_short_log_ids_merge_once_across_midnight_and_skip_ambiguous_matches(self):
        event_id = '12345678-1234-4000-8000-000073b13dc9'
        self.store.ingest([self.event(request_id=event_id, timestamp='2026-09-22T15:59:58Z',
                                      latency_ms=1000)])
        self.log.write_text(self.line('2026-09-23 00:00:01'), encoding='utf-8')
        self.store.import_log(self.log, 'main_log_checkpoint')
        report = self.store.report('2026-09-22', '2026-09-22')
        self.assertEqual(report['summary']['requests'], 1)
        self.assertEqual(report['clients'][0]['ip'], '192.0.2.20')
        self.assertEqual(report['recent'][0]['total_tokens'], 120)
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['requests'], 0)
        self.store.ingest([self.event(request_id='bbbbbbbb'+event_id[8:],
                                      timestamp='2026-09-22T15:59:59Z', latency_ms=1000)])
        both_days = self.store.report('2026-09-22', '2026-09-23')
        self.assertEqual(both_days['summary']['requests'], 3)
        self.assertEqual(next(c for c in both_days['clients'] if c['ip'])['known'], 0)

    def test_weekly_ip_uses_quota_window_and_snapshot_independent_of_date_filter(self):
        snapshot = stats.datetime.now(stats.TZ).replace(microsecond=0)
        since = snapshot - stats.timedelta(seconds=200)
        reset = since + stats.timedelta(days=7)
        windows = [{'limit_window_seconds': 604800, 'reset_at': reset.timestamp(), 'used_percent': 36}]
        with self.store.connect() as db:
            initial = [dict(windows=[dict(windows[0], used_percent=0)])]
            db.execute('INSERT INTO quota VALUES (?,?)', (since.isoformat(), json.dumps(initial)))
            db.execute('INSERT INTO quota VALUES (?,?)', (snapshot.isoformat(), json.dumps([{'windows': windows}])))
        lines = []
        for rid, seconds, ip, tokens in [('before', -1, 'local', 1000), ('first', 1, 'local', 75),
                                         ('other', 100, 'other', 25), ('later', 201, 'local', 1000)]:
            t = since + stats.timedelta(seconds=seconds)
            self.store.ingest([self.event(timestamp=t.isoformat(), request_id=rid, latency_ms=0,
                                          tokens={'total_tokens': tokens})])
            lines.append(self.line(t.strftime('%Y-%m-%d %H:%M:%S'), rid).replace('192.0.2.20', ip))
        self.log.write_text(''.join(lines), encoding='utf-8')
        self.store.import_log(self.log)
        for days in [('2020-01-01', '2020-01-01'), (since.date().isoformat(), snapshot.date().isoformat())]:
            clients = self.store.report(*days)['weekly_ip']['clients']
            self.assertEqual([(c['ip'], c['estimated_percent']) for c in clients], [('local', 27), ('other', 9)])

    def test_quota_activity_and_gaps(self):
        samples = [(0, 5), (300, 5), (600, 6), (900, 7), (2200, 10)]
        weights = self.store.allocate_quota(samples, [(100, 'direct', 3), (400, 'relay', 1), (1500, 'relay', 9)])
        self.assertEqual(weights, {'direct': 0.75, 'relay': 0.25})
        self.assertEqual(self.store.allocate_quota([(0, 2), (300, 3), (600, 2)], [(100, 'relay', 5)]), {})

    def test_new_quota_window_clears_share_but_preserves_seven_day_usage(self):
        rollover = stats.datetime.now(stats.TZ).replace(microsecond=0) - stats.timedelta(minutes=10)
        previous_reset = int(rollover.timestamp())
        next_reset = previous_reset + 604800
        with self.store.connect() as db:
            for minutes, used, reset in [(-10, 73, previous_reset), (-5, 75, previous_reset),
                                         (0, 0, next_reset), (5, 1, next_reset + 1)]:
                at = rollover + stats.timedelta(minutes=minutes)
                window = dict(limit_window_seconds=604800, used_percent=used, reset_at=reset)
                db.execute('INSERT INTO quota VALUES (?,?)', (at.isoformat(), json.dumps([dict(windows=[window])])))
        lines = []
        for rid, seconds, tokens in [('previous',-400,500), ('current',60,120)]:
            t = rollover + stats.timedelta(seconds=seconds)
            self.store.ingest([self.event(timestamp=t.isoformat(), request_id=rid, latency_ms=0,
                                          tokens={'total_tokens':tokens})])
            lines.append(self.line(t.strftime('%Y-%m-%d %H:%M:%S'), rid))
        self.log.write_text(''.join(lines), encoding='utf-8')
        self.store.import_log(self.log)
        week = self.store.report('2020-01-01', '2020-01-01')['weekly_ip']
        self.assertEqual(week['used_percent'], 1)
        self.assertEqual(week['clients'][0]['estimated_percent'], 1)
        self.assertEqual(week['clients'][0]['total_tokens'], 120)
        self.assertEqual([part['clients'][0]['total_tokens'] for part in week['seven_days']], [500, 120])

    def test_privacy_and_token_total(self):
        event = self.event(tokens=dict(input_tokens=100,output_tokens=20,cached_tokens=80,reasoning_tokens=10))
        self.assertEqual(event['total_tokens'], 120)
        payload = json.dumps(event)
        self.assertNotIn('secret', payload)
        self.assertNotIn('@example', payload)
        self.assertNotIn('Authorization', payload)

    def test_spool_recovery_is_idempotent(self):
        collector = stats.Collector(self.root, self.store)
        collector.spool.write_text(json.dumps([self.event()]), encoding='utf-8')
        collector.api = lambda *args: []
        collector.collect()
        collector.spool.write_text(json.dumps([self.event()]), encoding='utf-8')
        collector.collect()
        self.assertFalse(collector.spool.exists())
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['total_tokens'], 120)

    def test_stream_failure_overrides_http_200(self):
        self.store.ingest([self.event(failed=True)])
        self.log.write_text(self.line(), encoding='utf-8')
        self.store.import_log(self.log)
        self.assertEqual(self.store.report('2026-09-23', '2026-09-23')['summary']['failed'], 1)


if __name__ == '__main__':
    unittest.main()
