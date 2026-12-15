"""Runs submit_store.py against a pretend Store. No internet and no keys are used."""
import copy, os, sys, tempfile, unittest, zipfile
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent))
import submit_store as S


class Store:
    def __init__(self, old='1.0.1.0', pending=None):
        self.calls, self.pending, self.put = [], pending, None
        self.sub = {'id': 'new', 'visibility': 'Public', 'targetPublishMode': 'Immediate',
                    'allowTargetFutureDeviceFamilies': {'Desktop': True, 'Holographic': True},
                    'applicationPackages': [{'fileName': 'old.msixbundle', 'fileStatus': 'Uploaded', 'version': old}],
                    'listings': {'en-us': {'baseListing': {'description': 'keep', 'images': ['keep'], 'releaseNotes': 'x'}}}}

    def __call__(self, url, method='GET', headers=None, data=None, body=None):
        self.calls.append((method, url.replace(S.BASE, '')))
        if url == S.BASE:
            app = {'lastPublishedApplicationSubmission': {'id': 'pub'}}
            if self.pending:
                app['pendingApplicationSubmission'] = {'id': 'draft'}
            return app
        if url.endswith('/status'):
            return {'status': self.pending if '/draft/' in url else 'PreProcessing'}
        if body is not None:
            self.put = body
            return {'fileUploadUrl': 'https://x.blob.core.windows.net/a?sig=1+2'}
        return copy.deepcopy(self.sub)

    def changes(self):
        return [c for c in self.calls if c[0] != 'GET']


class Tests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.real = S.request
        os.environ.pop('STORE_REPLACE_DRAFT', None)

    def tearDown(self):
        S.request = self.real
        self.dir.cleanup()

    def package(self, version='1.4.6.0', name=S.IDENTITY):
        p = Path(self.dir.name) / 'Draftline.msixbundle'
        with zipfile.ZipFile(p, 'w') as z:
            z.writestr('AppxMetadata/AppxBundleManifest.xml', '<Bundle xmlns="http://schemas.microsoft.com/appx/2013/bundle"><Identity Name="%s" Publisher="%s" Version="%s"/></Bundle>' % (name, S.PUBLISHER, version))
        return p

    def run_it(self, store, package=None):
        S.request = store
        S.submit({}, package or self.package())

    def test_submit(self):
        s = Store()
        self.run_it(s)
        self.assertEqual([c[0] for c in s.changes()], ['POST', 'PUT', 'PUT', 'POST'])
        self.assertTrue(s.changes()[2][1].endswith('sig=1%2B2'))
        self.assertTrue(s.changes()[3][1].endswith('/new/commit'))
        self.assertEqual([p['fileStatus'] for p in s.put['applicationPackages']], ['PendingDelete', 'PendingUpload'])
        listing = s.put['listings']['en-us']['baseListing']
        self.assertEqual(listing['images'], ['keep'])
        self.assertTrue(listing['description'].startswith('keep\n\nFree trial: '))
        again = S.prepare(copy.deepcopy(s.put) | {'applicationPackages': []}, 'x', '1.4.9.0')
        self.assertEqual(again['listings']['en-us']['baseListing']['description'].count('Free trial: '), 1)
        self.assertEqual(listing['releaseNotes'].split('\n', 1)[1], (S.HERE / 'release-notes.txt').read_text(encoding='utf-8').strip())
        self.assertRegex(listing['releaseNotes'].split('\n', 1)[0], r'^Version \d+\.\d+\.\d+$')
        self.assertTrue(again['listings']['en-us']['baseListing']['releaseNotes'].startswith('Version 1.4.9\n'))
        self.assertEqual(s.put['allowTargetFutureDeviceFamilies'], {'Desktop': True, 'Holographic': False})
        self.assertEqual((s.put['visibility'], s.put['targetPublishMode']), ('Public', 'Immediate'))

    def test_older_version_changes_nothing(self):
        s = Store(old='1.4.6.0')
        self.assertRaises(ValueError, self.run_it, s)
        self.assertEqual(s.changes(), [])

    def test_draft_is_kept_unless_asked(self):
        s = Store(pending='PendingCommit')
        self.assertRaises(ValueError, self.run_it, s)
        self.assertEqual(s.changes(), [])
        os.environ['STORE_REPLACE_DRAFT'] = 'true'
        s = Store(pending='PendingCommit')
        self.run_it(s)
        self.assertEqual(s.changes()[0], ('DELETE', '/submissions/draft'))

    def test_submission_in_review_is_never_touched(self):
        os.environ['STORE_REPLACE_DRAFT'] = 'true'
        s = Store(pending='Certification')
        self.assertRaises(ValueError, self.run_it, s)
        self.assertEqual(s.changes(), [])

    def test_wrong_package(self):
        self.assertRaises(ValueError, S.package_version, self.package(name='Other'))


if __name__ == '__main__':
    unittest.main()
