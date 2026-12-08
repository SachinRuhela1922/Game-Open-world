"""
Downloads Poly Haven (CC0) models as glTF at a chosen texture resolution into the Unity project.
usage: python polyhaven_get.py <dest_root> <res> <category>/<asset_id> [...]
e.g.   python polyhaven_get.py OpenRoad/Assets/Resources/Realistic/Props 1k Industrial/Barrel_01
"""
import json, os, sys, urllib.request

UA = {'User-Agent': 'asset-browser/1.0'}


def get(url):
    for attempt in range(4):
        try:
            req = urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=180) as r:
                return r.read()
        except Exception:
            if attempt == 3:
                raise


def main():
    dest_root, res = sys.argv[1], sys.argv[2]
    for item in sys.argv[3:]:
        cat, aid = item.split('/')
        files = json.loads(get('https://api.polyhaven.com/files/' + aid))
        entry = files['gltf'].get(res) or files['gltf'][sorted(files['gltf'].keys())[0]]
        g = entry['gltf']
        out_dir = os.path.join(dest_root, cat, aid)
        if os.path.exists(out_dir):
            print('skip (exists)', item)
            continue
        os.makedirs(out_dir)
        name = os.path.basename(g['url'])
        with open(os.path.join(out_dir, name), 'wb') as fh:
            fh.write(get(g['url']))
        total = 0
        for rel, inc in g.get('include', {}).items():
            p = os.path.normpath(os.path.join(out_dir, rel))
            if not p.startswith(os.path.normpath(out_dir)):
                raise ValueError('bad include path ' + rel)
            os.makedirs(os.path.dirname(p), exist_ok=True)
            data = get(inc['url'])
            total += len(data)
            with open(p, 'wb') as fh:
                fh.write(data)
        print('OK', item, name, '%.1f MB' % (total / 1e6))


if __name__ == '__main__':
    main()
