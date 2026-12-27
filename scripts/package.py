"""Build a self-contained LoopFORGE desktop preview. Run from the repository root."""
import argparse
import hashlib
import json
import platform
import plistlib
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path


def run(*args):
    subprocess.run([str(x) for x in args], check=True, timeout=360)


def inventory(dest, desktop, version, runtime):
    dest.mkdir(parents=True)
    for path in [Path('LICENSE'), Path('THIRD_PARTY_NOTICES.md'), *Path('docs/licenses').glob('*.txt')]:
        shutil.copy(path, dest / path.name)
    for path in Path('data/climate').iterdir():
        shutil.copy(path, dest / ('climate-' + path.name))
    assets = json.loads((desktop / 'obj/project.assets.json').read_text(encoding='utf-8-sig'))
    packages = Path(next(iter(assets['packageFolders'])))
    components = []
    notices = []
    libs = [v['path'] for v in assets['libraries'].values() if v['type'] == 'package']
    libs.append('microsoft.netcore.app.runtime.' + runtime + '/' +
                next(x['version'] for x in assets['project']['frameworks']['net10.0']['downloadDependencies']
                     if x['name'].lower() == 'microsoft.netcore.app.runtime.' + runtime).strip('[]').split(',')[0])
    for name in sorted(libs):
        root = packages / name
        pkg = ET.parse(next(root.glob('*.nuspec')))
        def prop(k):
            return pkg.findtext('.//{*}' + k) or ''
        identity = prop('id') + '/' + prop('version')
        lic = prop('license')
        repo = pkg.find('.//{*}repository')
        url = prop('projectUrl')
        if repo is not None:
            url = repo.get('url', url).split('/tree/')[0].split('.git/')[0]
            if url.endswith('.git'): url = url[:-4]
            if repo.get('commit'):
                url += '/tree/' + repo.get('commit')
        notices.append('\n'.join([identity, lic, prop('copyright') or prop('authors'), url]))
        component = {'type': 'library', 'name': prop('id'), 'version': prop('version'),
                     'purl': 'pkg:nuget/' + identity, 'bom-ref': identity,
                     'hashes': [{'alg':'SHA-256','content':hashlib.sha256(next(root.glob('*.nupkg')).read_bytes()).hexdigest()}]}
        if lic in ('MIT', 'CDDL-1.0', 'BSD-3-Clause'):
            component['licenses'] = [{'license':{'id':lic}}]
        components.append(component)
        for f in root.iterdir():
            if f.name.lower().startswith(('license','third-party-notices')):
                shutil.copyfile(f, dest / (prop('id') + '-' + f.name))
    (dest / 'DEPENDENCIES.txt').write_text('\n\n'.join(notices), encoding='utf-8')
    data = {'bomFormat':'CycloneDX','specVersion':'1.5','version':1,
            'metadata':{'component':{'type':'application','name':'LoopFORGE Desktop','version':version,
                                     'description':'NuGet restore including build and cross-platform packages plus ' + runtime}},
            'components': components}
    (dest / 'sbom.cdx.json').write_text(json.dumps(data,indent=2)+'\n', encoding='utf-8')


def arrange_mac_runtime(folder, resources, executable):
    # Managed PE files in Contents/MacOS can acquire signatures in extended
    # attributes. Some sync tools drop them. Seal them as regular resources
    # and keep only native code and the entry assembly link in MacOS.
    managed = resources / 'Managed'
    managed.mkdir()
    for item in list(folder.iterdir()):
        if item.suffix.lower() in ('.dll', '.json'):
            item.rename(managed / item.name)
        elif item != executable:
            (managed / item.name).symlink_to(Path('../../MacOS') / item.name)
    entry = executable.name + '.dll'
    (folder / entry).symlink_to(Path('../Resources/Managed') / entry)


def build():
    parser = argparse.ArgumentParser()
    parser.add_argument('runtime',choices=['osx-arm64','win-x64'])
    parser.add_argument('--cross',action='store_true',help='Allow building Windows on a Mac without launching the executable')
    args = parser.parse_args()
    mac = args.runtime == 'osx-arm64'
    if mac and (sys.platform != 'darwin' or platform.machine() != 'arm64'):
        raise SystemExit('A native Apple Silicon runner is required')
    if not mac and sys.platform != 'win32' and not args.cross:
        raise SystemExit('A Windows runner is required for verification')
    desktop = Path('src/LoopForge.Desktop')
    version = ET.parse('Directory.Build.props').findtext('.//Version')
    root = Path('artifacts').resolve()
    root.mkdir(exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix=args.runtime+'-',dir=root))
    package = stage / ('LoopFORGE.app' if mac else 'LoopFORGE')
    folder = package / 'Contents/MacOS' if mac else package
    resources = package / 'Contents/Resources' if mac else folder
    run('dotnet','publish',desktop,'-r',args.runtime,'--self-contained','true','-c','Release',
        '-p:DebugType=None','-p:DebugSymbols=false',
        '-o',folder,'--disable-build-servers','-m:1')
    inventory(resources / 'Notices',desktop,version,args.runtime)
    executable = folder / ('LoopFORGE.Desktop' if mac else 'LoopFORGE.Desktop.exe')
    if not executable.is_file():
        raise SystemExit('No executable')
    output = root / ('LoopFORGE-'+version+'-'+args.runtime+'.zip')
    if mac:
        arrange_mac_runtime(folder, resources, executable)
        shutil.copyfile(desktop/'App.icns',resources/'App.icns')
        info = dict(CFBundleName='LoopFORGE',CFBundleDisplayName='LoopFORGE',CFBundlePackageType='APPL',
                    CFBundleIdentifier='io.github.christian-ri.loopforge',CFBundleExecutable=executable.name,
                    CFBundleShortVersionString=version.split('-')[0],CFBundleVersion=version.split('-')[0],
                    CFBundleIconFile='App.icns',NSHighResolutionCapable=True,NSPrincipalClass='NSApplication')
        (package/'Contents/Info.plist').write_bytes(plistlib.dumps(info))
        run('codesign','--force','--deep','--sign','-',package)
        run('codesign','--verify','--deep','--strict',package)
        run('ditto','--norsrc','-c','-k','--keepParent',package,stage/output.name)
        unpacked = stage / 'extracted'
        run('ditto','--noextattr','-x','-k',stage/output.name,unpacked)
        run('codesign','--verify','--deep','--strict',unpacked/package.name)
        executable = unpacked / executable.relative_to(stage)
    if mac or sys.platform == 'win32':
        smoke = stage / 'smoke'
        smoke.mkdir(exist_ok=True)
        shutil.copy('tests/cases/rooms.ifc', smoke / 'rooms.ifc')
        try:
            run(executable,'--smoke',smoke)
        finally:
            if (smoke/'error.txt').exists():
                print((smoke/'error.txt').read_text(encoding='utf-8'))
        for filename in ['home.png','ifc-preview.png','ifc-building.png','ifc-review.png','blank.png','recent.png','joined.png','circuit.lpfg',
                         'desktop.png','pipe.png','schedule.png','ifc.png','dxf.png','design.png','report/results.json',
                         'bungalow.png','bungalow-bath.png','bungalow-graph.png','building-basement-underlay.png',
                         'building-contours.png','building-3d.png','building-elevation.png','building-storey-loads.png','building-surfaces.png',
                         'parallel.png','parallel.lpfg','parallel-draft/verfahren-b.html',
                         'guide-Building.png','guide-Rooms.png','guide-Emitters.png','guide-Results.png','guide-Documents.png',
                         'building-system-characteristic.png','building-evidence.png','evidence-dialog.png','temperatures.png',
                         'bungalow-report/evidence.json','bungalow-report/verfahren-b.html','bungalow-report/verfahren-b.json',
                         'hydraulic-Plan.png','hydraulic-Critical.png','hydraulic-Pressure.png',
                         'hydraulic-Heat.png','hydraulic-Comparison.png','hydraulic-Before.png',
                         'bungalow-report/hydraulics.svg','bungalow-report/paths.json',
                         'bungalow-report/building.lpfg','bungalow-report/plan.dxf']:
            if not (smoke/filename).stat().st_size:
                raise SystemExit('Smoke test output missing')
    if not mac:
        shutil.make_archive(str(stage/output.name)[:-4],'zip',stage,package.name)
    (stage/output.name).replace(output)
    print(package)
    print(output, hashlib.sha256(output.read_bytes()).hexdigest())


if __name__ == '__main__':
    build()
