from pathlib import Path
import hashlib,json,zipfile,sys
def sha(data):
    return hashlib.sha256(data).hexdigest()
def assemble(prior, patch, destination):
    images=[(prior/'PaperOrbit.exe').read_bytes()]
    with zipfile.ZipFile(prior/'PaperOrbitHost-v0.6.3.zip') as archive:
        images.append(archive.read('PaperOrbit.Host.exe'))
    destination.mkdir(exist_ok=True)
    with zipfile.ZipFile(patch) as archive:
        index=json.loads(archive.read('index.json'))
        assert [sha(im) for im in images]==index['prior'], 'Base release differs'
        for name in ['PaperOrbit.exe','PaperOrbit.Host.exe','PaperOrbitHost-v0.6.4.zip']:
            recipe=index['files'][name]; content=bytearray()
            for item in recipe['pieces']:
                if isinstance(item,str):
                    chunk=archive.read(item)
                    assert sha(chunk)==item
                else:
                    image,start,size=item; chunk=memoryview(images[image])[start:start+size]
                content.extend(chunk)
            assert sha(content)==recipe['sha256'], 'Incorrect artifact '+name
            (destination/name).write_bytes(content)
            if name=='PaperOrbit.Host.exe': images.append(content)
if __name__=='__main__':
    assemble(*(Path(p) for p in sys.argv[1:]))
