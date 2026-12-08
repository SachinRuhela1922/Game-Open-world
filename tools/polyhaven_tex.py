"""
Downloads Poly Haven (CC0) texture sets (diffuse + GL normal) as jpg into <dest>/textures/.
usage: python polyhaven_tex.py <dest_dir> <diff_res> <nor_res> <asset_id> [...]
"""
import json, os, sys, urllib.request

UA = {'User-Agent': 'asset-browser/1.0'}


def get(url):
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=180) as r:
                return r.read()
        except Exception:
            if attempt == 3:
                raise


def main():
    dest, dres, nres = sys.argv[1], sys.argv[2], sys.argv[3]
    out = os.path.join(dest, 'textures')
    os.makedirs(out, exist_ok=True)
    for aid in sys.argv[4:]:
        files = json.loads(get('https://api.polyhaven.com/files/' + aid))
        for key, res in (('Diffuse', dres), ('nor_gl', nres)):
            m = files.get(key)
            if not m:
                print('missing', aid, key)
                continue
            e = (m.get(res) or m[sorted(m.keys())[0]])['jpg']
            name = os.path.basename(e['url'])
            p = os.path.join(out, name)
            if os.path.exists(p):
                continue
            data = get(e['url'])
            with open(p, 'wb') as fh:
                fh.write(data)
            print('OK', name, '%.1f MB' % (len(data) / 1e6))


if __name__ == '__main__':
    main()
