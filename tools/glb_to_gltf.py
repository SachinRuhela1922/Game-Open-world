"""
Converts .glb models into .gltf + .bin + separate image files, so Unity imports the
textures with its own TextureImporter (DXT/BC compression, max size) instead of
glTFast's uncompressed RGBA32 copies embedded in the model.

Each image is written as  <name>_tex/<index>_<label>__<role>.<png|jpg>  where role is
  c = colour (sRGB), l = linear data (metal/rough/occlusion), n = normal map.
Assets/Scripts/Editor/GltfTextureImport.cs reads that role when Unity imports the image.

The original .glb (and its .meta) is moved into the backup folder, keeping its path.

usage: python glb_to_gltf.py <backup_dir> <assets_root> <file.glb> [<file.glb> ...]
"""
import json, os, re, shutil, struct, sys

ROLE_PRIORITY = {'n': 3, 'c': 2, 'l': 1}


def read_glb(path):
    with open(path, 'rb') as fh:
        data = fh.read()
    magic, version, length = struct.unpack_from('<III', data, 0)
    if magic != 0x46546C67 or version != 2:
        raise ValueError('not a glTF 2 binary')
    jlen, jtype = struct.unpack_from('<II', data, 12)
    doc = json.loads(data[20:20 + jlen].decode('utf-8'))
    off = 20 + jlen
    binc = b''
    if off + 8 <= len(data):
        blen, btype = struct.unpack_from('<II', data, off)
        if btype == 0x004E4942:
            binc = data[off + 8: off + 8 + blen]
    return doc, binc


def texture_image(doc, tex_index):
    texs = doc.get('textures', [])
    if tex_index is None or tex_index >= len(texs):
        return None
    t = texs[tex_index]
    if 'source' in t:
        return t['source']
    for ext in t.get('extensions', {}).values():
        if isinstance(ext, dict) and 'source' in ext:
            return ext['source']
    return None


def image_roles(doc):
    roles = {}

    def mark(info, role):
        if not isinstance(info, dict) or 'index' not in info:
            return
        img = texture_image(doc, info['index'])
        if img is None:
            return
        if ROLE_PRIORITY[role] > ROLE_PRIORITY.get(roles.get(img), 0):
            roles[img] = role

    for m in doc.get('materials', []):
        pbr = m.get('pbrMetallicRoughness', {})
        mark(pbr.get('baseColorTexture'), 'c')
        mark(pbr.get('metallicRoughnessTexture'), 'l')
        mark(m.get('normalTexture'), 'n')
        mark(m.get('occlusionTexture'), 'l')
        mark(m.get('emissiveTexture'), 'c')
        ex = m.get('extensions', {})
        sg = ex.get('KHR_materials_pbrSpecularGlossiness', {})
        mark(sg.get('diffuseTexture'), 'c')
        mark(sg.get('specularGlossinessTexture'), 'c')
        sp = ex.get('KHR_materials_specular', {})
        mark(sp.get('specularTexture'), 'l')
        mark(sp.get('specularColorTexture'), 'c')
        cc = ex.get('KHR_materials_clearcoat', {})
        mark(cc.get('clearcoatTexture'), 'l')
        mark(cc.get('clearcoatRoughnessTexture'), 'l')
        mark(cc.get('clearcoatNormalTexture'), 'n')
        mark(ex.get('KHR_materials_transmission', {}).get('transmissionTexture'), 'l')
    return roles


def remap_buffer_views(node, mapping):
    if isinstance(node, dict):
        for k, v in node.items():
            if k == 'bufferView' and isinstance(v, int):
                node[k] = mapping[v]
            else:
                remap_buffer_views(v, mapping)
    elif isinstance(node, list):
        for v in node:
            remap_buffer_views(v, mapping)


def safe(s, n=40):
    s = re.sub(r'[^A-Za-z0-9_-]+', '_', s or '').strip('_')
    return s[:n] or 'img'


def convert(path, backup_dir, assets_root):
    doc, binc = read_glb(path)
    if 'EXT_meshopt_compression' in doc.get('extensionsUsed', []):
        raise ValueError('meshopt-compressed model: not converted')
    folder = os.path.dirname(path)
    name = os.path.splitext(os.path.basename(path))[0]
    tex_dir_name = name + '_tex'
    tex_dir = os.path.join(folder, tex_dir_name)
    bin_name = name + '_data.bin'
    gltf_path = os.path.join(folder, name + '.gltf')
    for p in (tex_dir, gltf_path, os.path.join(folder, bin_name)):
        if os.path.exists(p):
            raise ValueError('output already exists: ' + p)

    roles = image_roles(doc)
    images = doc.get('images', [])
    image_views = set()
    written = []
    if images:
        os.makedirs(tex_dir)
    for i, im in enumerate(images):
        if 'bufferView' not in im:
            continue  # already an external file
        bv = doc['bufferViews'][im['bufferView']]
        if bv.get('buffer', 0) != 0:
            raise ValueError('image in a non-embedded buffer')
        start = bv.get('byteOffset', 0)
        data = binc[start:start + bv['byteLength']]
        if data[:8] == b'\x89PNG\r\n\x1a\n':
            ext = '.png'
        elif data[:3] == b'\xff\xd8\xff':
            ext = '.jpg'
        else:
            raise ValueError('image %d is neither PNG nor JPEG' % i)
        role = roles.get(i, 'c')
        fname = '%02d_%s__%s%s' % (i, safe(im.get('name')), role, ext)
        with open(os.path.join(tex_dir, fname), 'wb') as fh:
            fh.write(data)
        written.append((fname, role))
        image_views.add(im['bufferView'])
        im.pop('bufferView')
        im.pop('mimeType', None)
        im['uri'] = tex_dir_name + '/' + fname

    # Repack the binary without the image bytes
    old_views = doc.get('bufferViews', [])
    mapping = {}
    new_views = []
    out = bytearray()
    for idx, bv in enumerate(old_views):
        if idx in image_views:
            continue
        if bv.get('buffer', 0) != 0:
            raise ValueError('more than one buffer')
        start = bv.get('byteOffset', 0)
        while len(out) % 16:
            out.append(0)
        nb = dict(bv)
        nb['byteOffset'] = len(out)
        out += binc[start:start + bv['byteLength']]
        mapping[idx] = len(new_views)
        new_views.append(nb)
    while len(out) % 4:
        out.append(0)
    for im in images:
        if 'bufferView' in im:
            raise ValueError('image left in buffer')
    doc['bufferViews'] = new_views
    remap_buffer_views({k: v for k, v in doc.items() if k != 'bufferViews'}, mapping)
    if not new_views:
        doc.pop('bufferViews', None)
    buffers = doc.get('buffers', [])
    if buffers:
        buffers[0] = {'byteLength': len(out), 'uri': bin_name}
        with open(os.path.join(folder, bin_name), 'wb') as fh:
            fh.write(out)
    with open(gltf_path, 'w', encoding='utf-8') as fh:
        json.dump(doc, fh, ensure_ascii=False, separators=(',', ':'))

    # Move the original model (and its .meta) to the backup folder
    rel = os.path.relpath(path, assets_root)
    dst = os.path.join(backup_dir, rel)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    shutil.move(path, dst)
    if os.path.exists(path + '.meta'):
        shutil.move(path + '.meta', dst + '.meta')
    counts = {r: sum(1 for _, x in written if x == r) for r in 'cln'}
    return len(written), counts, len(out)


def main():
    backup_dir, assets_root = sys.argv[1], sys.argv[2]
    failed = 0
    for path in sys.argv[3:]:
        try:
            n, counts, binlen = convert(path, backup_dir, assets_root)
            print('OK   %-60s images=%3d %s bin=%.1f MB' % (os.path.basename(path), n, counts, binlen / 1e6))
        except Exception as ex:
            failed += 1
            print('FAIL %-60s %s' % (os.path.basename(path), ex))
    sys.exit(1 if failed else 0)


if __name__ == '__main__':
    main()
