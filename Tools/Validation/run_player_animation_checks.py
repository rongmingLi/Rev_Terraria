#!/usr/bin/env python3
"""Run the native-evidence animation checks using the project's installed Unity SDK."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import tempfile


def version_key(path):
    return tuple(int(part) for part in re.findall(r'\d+', path.name))


def main():
    project = Path(__file__).resolve().parents[2]
    version = re.search(r'^m_EditorVersion: (.+)$',
                        (project / 'ProjectSettings/ProjectVersion.txt').read_text(), re.M)[1]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sdk', type=Path, default=Path('/Applications/Unity/Hub/Editor') / version /
                        'Unity.app/Contents/Resources/Scripting/DotNetSdk')
    sdk = parser.parse_args().sdk
    compilers = sorted((sdk / 'sdk').glob('*/Roslyn/bincore/csc.dll'))
    reference_packs = sorted((sdk / 'packs/Microsoft.NETCore.App.Ref').glob('*'), key=version_key)
    if not compilers or not reference_packs or not (sdk / 'dotnet').is_file():
        parser.error('Unity .NET SDK not found; pass --sdk with its DotNetSdk directory.')
    references = reference_packs[-1]
    major = references.name.split('.')[0]
    target = f'net{major}.0'
    with tempfile.TemporaryDirectory(prefix='player-animation-checks-') as directory:
        output = Path(directory)
        assembly = output / 'Checks.dll'
        arguments = ['-nologo', '-target:exe', f'-out:"{assembly}"']
        arguments += [f'-r:"{path}"' for path in sorted((references / 'ref' / target).glob('*.dll'))]
        arguments += [f'"{project / source}"' for source in (
            'Assets/Scripts/Player/PlayerAnimationState.cs', 'Assets/Scripts/Player/PlayerItemPose.cs',
            'Assets/Scripts/Player/PlayerEyeState.cs', 'Tools/Validation/PlayerExpressionChecks.cs',
            'Tools/Validation/PlayerAnimationChecks.cs', 'Tools/Validation/PlayerItemPoseChecks.cs')]
        response = output / 'compile.rsp'
        response.write_text('\n'.join(arguments))
        subprocess.run([str(sdk / 'dotnet'), str(compilers[-1]), '@' + str(response)], check=True)
        assembly.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': target, 'framework': {'name': 'Microsoft.NETCore.App', 'version': references.name}}}))
        subprocess.run([str(sdk / 'dotnet'), str(assembly)], check=True)


if __name__ == '__main__':
    main()
