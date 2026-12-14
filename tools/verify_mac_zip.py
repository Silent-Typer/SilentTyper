"""Validate the released Mac archive on any build host. Native launch remains a separate test."""
import hashlib
import plistlib
import struct
import sys
import zipfile

def slices(data):
    if data[:4] != bytes.fromhex("cafebabe"):
        yield data
        return
    for i in range(struct.unpack_from(">I", data, 4)[0]):
        offset, size = struct.unpack_from(">II", data, 16 + 20*i)
        yield data[offset:offset+size]

def verify(image, resources=None):
    assert image[:4] == bytes.fromhex("cffaedfe")
    pos = 32
    for _ in range(struct.unpack_from("<I", image, 16)[0]):
        cmd, size = struct.unpack_from("<II", image, pos)
        if cmd == 29:
            start, length = struct.unpack_from("<II", image, pos + 8)
            break
        pos += size
    else:
        raise ValueError("Missing LC_CODE_SIGNATURE")
    sig = image[start:start+length]
    assert sig[:4] == bytes.fromhex("fade0cc0")
    offsets = dict(struct.iter_unpack(">II", sig[12:12+8*struct.unpack_from(">I",sig,8)[0]]))
    cd = sig[offsets[0]:]
    cd = cd[:struct.unpack_from(">I",cd,4)[0]]
    assert cd[:4] == bytes.fromhex("fade0c02")
    hashes, _, special, count, limit = struct.unpack_from(">5I",cd,16)
    width, kind, _, page = cd[36:40]
    assert (width,kind)==(32,2) and limit==start
    step = 1 << page
    assert count == (limit+step-1)//step
    for i in range(count):
        digest = hashlib.sha256(image[i*step:min(limit,(i+1)*step)]).digest()
        assert digest == cd[hashes+i*width:hashes+(i+1)*width], ("page",i)
    if resources:
        for index, raw in resources.items():
            assert special >= index
            assert hashlib.sha256(raw).digest() == cd[hashes-index*width:hashes-(index-1)*width], index
    return hashlib.sha256(cd).digest()[:20]

def check(path):
    with zipfile.ZipFile(path) as z:
        assert z.testzip() is None
        base = "SilentTyper.app/Contents/"
        info = z.read(base+"Info.plist")
        name = "MacOS/"+plistlib.loads(info)["CFBundleExecutable"]
        assert z.getinfo(base+name).external_attr >> 16 & 0o111
        seal = z.read(base+"_CodeSignature/CodeResources")
        files = plistlib.loads(seal)["files2"]
        main = z.read(base+name)
        assert main[4:8] == bytes.fromhex("0c000001")
        verify(main,{1:info,3:seal})
        marker = main.index(bytes.fromhex("8b1202b96a612038727b930214d7a032"))
        header = struct.unpack_from("<Q",main,marker-8)[0]
        assert 0 < header < len(main) and b"SilentTyper.dll" in main[header:]
        for key, entry in files.items():
            data = z.read(base+key)
            if "cdhash" in entry:
                images = list(slices(data))
                assert any(image[4:8] == bytes.fromhex("0c000001") for image in images)
                assert entry["cdhash"] in [verify(image) for image in images], key
            else:
                assert hashlib.sha256(data).digest() == entry["hash2"]
        expected = set(files) | {name,"Info.plist","_CodeSignature/CodeResources"}
        assert expected == {n[len(base):] for n in z.namelist() if n.startswith(base) and not n.endswith("/")}
        print("PASS: ARM64, executable mode, .NET payload, code pages, metadata, libraries and resources")

if __name__ == "__main__":
    check(sys.argv[1])
