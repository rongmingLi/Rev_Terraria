"""Compile the current gameplay scripts and exercise item systems outside Play Mode."""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
from pathlib import Path


def main():
    project = Path(__file__).resolve().parents[2]
    version = re.search(r'^m_EditorVersion: (.+)$',
                        (project / 'ProjectSettings/ProjectVersion.txt').read_text(), re.M)[1]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sdk', type=Path, default=Path('/Applications/Unity/Hub/Editor') / version /
                        'Unity.app/Contents/Resources/Scripting/DotNetSdk')
    sdk = parser.parse_args().sdk
    responses = list(project.glob('Library/Bee/artifacts/*/Assembly-CSharp.rsp'))
    if not responses:
        parser.error('Import the project in its Unity Editor once to generate the compiler response file.')
    response = max(responses, key=lambda path: path.stat().st_mtime)
    compiler = [sdk / 'dotnet', next(sdk.glob('sdk/*/Roslyn/bincore/csc.dll'))]

    with tempfile.TemporaryDirectory(prefix='terraria-item-checks-') as directory:
        out = Path(directory)
        assembly = out / 'Assembly-CSharp.dll'
        arguments = [line for line in response.read_text().splitlines()
                     if not line.startswith(('-out:', '-refout:', '"Assets/Scripts/'))]
        arguments += [f'-out:"{assembly}"']
        arguments += [f'"{source}"' for source in sorted(project.glob('Assets/Scripts/**/*.cs'))]
        rsp = out / 'compile.rsp'
        rsp.write_text('\n'.join(arguments))
        subprocess.run([*compiler, '@' + str(rsp)], cwd=project, check=True)

        pack = next(sdk.glob('packs/Microsoft.NETCore.App.Ref/*/ref/net*'))
        engine = sdk.parent / 'Managed/UnityEngine'
        for dependency in engine.glob('UnityEngine*.dll'):
            shutil.copy2(dependency, out)
        json_dll = next(project.glob('Library/PackageCache/com.unity.nuget.newtonsoft-json@*/Runtime/Newtonsoft.Json.dll'))
        shutil.copy2(json_dll, out)
        for name in ('Unity.InputSystem.dll', 'UnityEngine.UI.dll'):
            shutil.copy2(project / 'Library/ScriptAssemblies' / name, out)

        checks = out / 'Checks.dll'
        references = [*pack.glob('*.dll'), assembly, out / 'UnityEngine.CoreModule.dll', out / json_dll.name]
        subprocess.run([*compiler, '-nologo', '-target:exe', f'-out:{checks}',
                        *[f'-r:{path}' for path in references],
                        'Tools/Validation/ItemSystemChecks.cs'],
                       cwd=project, check=True)
        checks.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': pack.name, 'framework': {'name': 'Microsoft.NETCore.App', 'version': pack.parent.parent.name}}}))
        subprocess.run([sdk / 'dotnet', checks], cwd=project, check=True)


if __name__ == '__main__':
    main()
