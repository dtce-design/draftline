"""Sends the Draftline package to the Microsoft Store (same method as DTCE Tool Kit).

  python store/submit_store.py status
  python store/submit_store.py submit <package.msixbundle>

The keys are read only from the environment: STORE_TENANT_ID, STORE_CLIENT_ID, STORE_CLIENT_SECRET.
Description, pictures, price, audience and publishing mode of the last published submission are kept.
A draft that was never submitted is deleted only with STORE_REPLACE_DRAFT=true. A submission in review is never touched."""
import json, os, re, sys, tempfile, time, urllib.error, urllib.parse, urllib.request, zipfile
from pathlib import Path
import xml.etree.ElementTree as ET

APP_ID = '9NBT7HWRWDVS'
IDENTITY = 'DTCE.Draftline2D'
PUBLISHER = 'CN=DBEDF414-F57B-457B-A9EC-C38F24535F31'
BASE = 'https://manage.devcenter.microsoft.com/v1.0/my/applications/' + APP_ID
HERE = Path(__file__).parent
EDITABLE = ('PendingCommit', 'None', 'CommitFailed')
ACCEPTED = ('PreProcessing', 'Certification', 'PendingPublication', 'Publishing', 'Published', 'Release')


def required(name):
    value = os.environ.get(name, '').strip()
    if not value:
        raise ValueError('Missing secret: ' + name)
    return value


def request(url, method='GET', headers=None, data=None, body=None):
    headers = dict(headers or {})
    if body is not None:
        data = json.dumps(body).encode()
        headers['Content-Type'] = 'application/json'
    try:
        with urllib.request.urlopen(urllib.request.Request(url, data=data, headers=headers, method=method), timeout=300) as response:
            raw = response.read()
            return json.loads(raw) if raw else None
    except urllib.error.HTTPError as error:
        detail = ''
        try:
            fault = json.loads(error.read())
            if isinstance(fault.get('error'), dict):
                fault = fault['error']
            detail = str(fault.get('code') or fault.get('error') or '') + ': ' + str(fault.get('message') or fault.get('error_description') or '')
            for name in ('STORE_CLIENT_SECRET', 'STORE_CLIENT_ID', 'STORE_TENANT_ID'):
                value = os.environ.get(name, '').strip()
                if value:
                    detail = detail.replace(value, '[redacted]')
            detail = re.sub(r'https?://\S+', '[URL]', detail)[:500]
        except (ValueError, AttributeError):
            pass
        raise RuntimeError('Store request failed: HTTP %s during %s. %s' % (error.code, method, detail)) from None
    except urllib.error.URLError:
        raise RuntimeError('Store connection failed.') from None


def mask(value):
    if os.environ.get('GITHUB_ACTIONS') == 'true':
        print('::add-mask::' + value, flush=True)


def sign_in():
    tenant, client, secret = (required(k) for k in ('STORE_TENANT_ID', 'STORE_CLIENT_ID', 'STORE_CLIENT_SECRET'))
    form = {'grant_type': 'client_credentials', 'client_id': client, 'client_secret': secret, 'resource': 'https://manage.devcenter.microsoft.com'}
    token = request('https://login.microsoftonline.com/' + urllib.parse.quote(tenant, safe='') + '/oauth2/token', 'POST',
                    {'Content-Type': 'application/x-www-form-urlencoded'}, urllib.parse.urlencode(form).encode())['access_token']
    mask(token)
    return {'Authorization': 'Bearer ' + token}


def number(version):
    return tuple(int(x) for x in version.split('.'))


def package_version(package):
    with zipfile.ZipFile(package) as z:
        identity = ET.fromstring(z.read('AppxMetadata/AppxBundleManifest.xml')).find('{*}Identity')
    if identity.get('Name') != IDENTITY or identity.get('Publisher') != PUBLISHER:
        raise ValueError('This is not the Draftline package')
    return identity.get('Version')


def prepare(submission, filename, version):
    """The last submission with the new package in place of the old ones."""
    # What's new starts with the version, e.g. "Version 1.4.10".
    short = '.'.join(str(version).split('.')[:3])
    notes = ('Version %s' % short) + '\n' + (HERE / 'release-notes.txt').read_text(encoding='utf-8').strip()
    if not 1 <= len(notes) <= 1500:
        raise ValueError('release-notes.txt must have 1 to 1500 characters')
    old = [p for p in submission.get('applicationPackages', []) if p.get('fileStatus') != 'PendingUpload']
    for p in old:
        if p.get('version') and number(p['version']) >= number(version):
            raise ValueError('The Store already has version %s; %s is not newer' % (p['version'], version))
        p['fileStatus'] = 'PendingDelete'
    submission['applicationPackages'] = old + [{'fileName': filename, 'fileStatus': 'PendingUpload'}]
    # The package is for Windows computers only. The first version, a web app, was also offered to other devices.
    families = submission.get('allowTargetFutureDeviceFamilies')
    if families:
        submission['allowTargetFutureDeviceFamilies'] = {name: name == 'Desktop' for name in families}
    submission['notesForCertification'] = (HERE / 'certification-notes.txt').read_text(encoding='utf-8').strip()
    trial = (HERE / 'trial-note.txt').read_text(encoding='utf-8').strip()
    for listing in submission.get('listings', {}).values():
        base = listing['baseListing']
        base['releaseNotes'] = notes
        # The last paragraph of the description tells about the trial; the rest is kept.
        kept = (base.get('description') or '').split('\n\nFree trial: ')[0].rstrip()
        base['description'] = kept + '\n\n' + trial
        if len(base['description']) > 10000:
            raise ValueError('The description is too long')
        for override in (listing.get('platformOverrides') or {}).values():
            if isinstance(override, dict) and 'releaseNotes' in override:
                override['releaseNotes'] = notes
    return submission


def status(headers):
    app = request(BASE, headers=headers)
    print('App: ' + str(app.get('primaryName')))
    for label, key in (('Last published', 'lastPublishedApplicationSubmission'), ('Pending', 'pendingApplicationSubmission')):
        ref = app.get(key)
        if not ref:
            print(label + ': none')
            continue
        url = BASE + '/submissions/' + ref['id']
        sub, state = request(url, headers=headers), request(url + '/status', headers=headers)
        print('%s: %s, versions %s, status %s' % (label, ref['id'], ', '.join(str(p.get('version')) for p in sub.get('applicationPackages', [])) or 'none', state.get('status')))
        print('  publishing: %s, visibility: %s, languages: %s' % (sub.get('targetPublishMode'), sub.get('visibility'), ', '.join(sub.get('listings', {}))))
        print('  price: %s, trial: %s' % ((sub.get('pricing') or {}).get('priceId'), (sub.get('pricing') or {}).get('trialPeriod')))
        for kind in ('errors', 'warnings'):
            for item in (state.get('statusDetails') or {}).get(kind) or []:
                print('  %s: %s %s' % (kind[:-1], item.get('code', ''), item.get('details', '')))


def submit(headers, package):
    version = package_version(package)
    app = request(BASE, headers=headers)
    published = app.get('lastPublishedApplicationSubmission')
    if not published:
        raise ValueError('The app has no published submission yet')
    # Everything is checked before anything in the Store is changed.
    prepare(request(BASE + '/submissions/' + published['id'], headers=headers), package.name, version)
    pending = app.get('pendingApplicationSubmission')
    if pending:
        url = BASE + '/submissions/' + pending['id']
        state = request(url + '/status', headers=headers)['status']
        if state not in EDITABLE:
            raise ValueError('Another submission is there with status %s. It was not changed.' % state)
        if os.environ.get('STORE_REPLACE_DRAFT', '').strip().lower() != 'true':
            raise ValueError('There is a draft that was never submitted (%s). It was not changed.' % pending['id'])
        print('Deleting the unfinished draft ' + pending['id'], flush=True)
        request(url, 'DELETE', headers)
    submission = request(BASE + '/submissions', 'POST', headers)
    url = BASE + '/submissions/' + submission['id']
    print('Created submission ' + submission['id'], flush=True)
    print('Device families before: %s' % submission.get('allowTargetFutureDeviceFamilies'))
    updated = request(url, 'PUT', headers, body=prepare(submission, package.name, version))
    print('Device families now: %s' % (updated or {}).get('allowTargetFutureDeviceFamilies'), flush=True)
    upload = (updated or {}).get('fileUploadUrl') or ''
    parsed = urllib.parse.urlsplit(upload)
    if parsed.scheme != 'https' or not (parsed.hostname or '').endswith('.blob.core.windows.net'):
        raise ValueError('Unexpected upload address; the draft was not submitted')
    mask(upload)
    with tempfile.TemporaryDirectory() as folder:
        archive = Path(folder) / 'submission.zip'
        with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
            z.write(package, package.name)
        print('Uploading %s (%s)' % (package.name, version), flush=True)
        request(upload.replace('+', '%2B'), 'PUT', {'x-ms-blob-type': 'BlockBlob', 'Content-Type': 'application/zip'}, archive.read_bytes())
    request(url + '/commit', 'POST', headers)
    for _ in range(40):
        reply = request(url + '/status', headers=headers)
        state = reply['status']
        print('Store status: ' + state, flush=True)
        if state.endswith('Failed') or state == 'Canceled':
            for item in (reply.get('statusDetails') or {}).get('errors') or []:
                print('  error: %s %s' % (item.get('code', ''), item.get('details', '')))
            raise RuntimeError('The Store did not accept the submission')
        if state in ACCEPTED:
            print('Version %s is submitted. Microsoft now reviews it.' % version)
            return
        time.sleep(15)
    raise RuntimeError('No answer yet from the Store; check the status before trying again')


def main(args):
    if args[:1] == ['submit'] and len(args) == 2:
        package = Path(args[1]).resolve()
        package_version(package)
        submit(sign_in(), package)
    elif args == ['status']:
        status(sign_in())
    else:
        raise ValueError('Use: status, or submit <package.msixbundle>')


if __name__ == '__main__':
    try:
        main(sys.argv[1:])
    except (ValueError, RuntimeError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
