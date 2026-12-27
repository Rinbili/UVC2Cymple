"""Build local Windows setup from the existing native build and supplied ADB distribution."""
import hashlib, io, os, subprocess, zipfile
from pathlib import Path
os.chdir(Path(__file__).resolve().parents[1])
work=Path('build/winsetup')
work.mkdir(exist_ok=True,parents=True)
out=Path('dist/UVC2CympleSetup-1.1.0-rc1.exe')
out.parent.mkdir(exist_ok=True)
files={}
# Read only the five ADB distribution files from the supplied local installer.
reference = Path(os.environ.get("CYMPLE_REFERENCE","../CympleSteamFrameSetup_2.0.5.exe")).read_bytes()
if hashlib.sha256(reference).hexdigest() != "2048bc7982b801d9fd96b99a25032d5a6665c7f2758378155c57b15f638a366b":
    raise ValueError("Expected the local 2.0.5 reference package")
end = reference.rfind(bytes.fromhex("504b0506"))
with zipfile.ZipFile(io.BytesIO(reference[:end+22])) as z:
    for name in ['adb.exe','AdbWinApi.dll','AdbWinUsbApi.dll','libwinpthread-1.dll','ADB_NOTICE.txt']:
        files[name]=z.read(name)
for name in ['manage.sh','usb-rule.sh']:
    files[name]=Path('setup',name).read_bytes().replace(b'\r\n',b'\n')
files['sender']=Path('build/uvc2cymple').read_bytes()
assert files['sender'][:4]==b'\x7fELF' and files['sender'][18:20]==b'\xb7\x00'
lines=[]
opts=[]
for name,data in files.items():
    f=work/name
    f.write_bytes(data)
    opts.append('/resource:'+str(f)+','+name)
    lines.append('{"'+name+'","'+hashlib.sha256(data).hexdigest()+'"},')
source=work/'Payload.cs'
source.write_text('using System.Collections.Generic; internal static class Payload {internal static readonly Dictionary<string,string> Files=new Dictionary<string,string>{'+''.join(lines)+'};}')
csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
subprocess.run([csc,'/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
                '/out:'+str(out),'/win32manifest:'+str(Path('setup/setup.manifest')),'/r:System.Drawing.dll',
                '/r:System.Windows.Forms.dll',*opts,source,Path('setup/Setup.cs')],check=True)
test=work/'test-setup.exe'
subprocess.run([csc,'/nologo','/target:exe','/main:TestSetup','/define:SETUP_TEST','/platform:x64',
                '/codepage:65001','/out:'+str(test),'/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
                *opts,source,Path('setup/Setup.cs'),Path('setup/TestSetup.cs')],check=True)
subprocess.run([test.resolve()],check=True,timeout=30)
print(out, out.stat().st_size)
subprocess.run([out.resolve(),'--check'],cwd=work,check=True,timeout=30)
(out.with_suffix('.exe.sha256')).write_bytes((hashlib.sha256(out.read_bytes()).hexdigest()+'  '+out.name+'\n').encode())
