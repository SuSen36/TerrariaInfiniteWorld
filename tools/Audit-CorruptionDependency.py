"""Replay a frozen owner chain and retain the first Corruption dependency closure."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess

import ChunkChain as chain


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', type=Path, required=True)
    parser.add_argument('--dll', type=Path, required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--x', type=int, choices=range(21), required=True)
    parser.add_argument('--y', type=int, choices=range(7), required=True)
    parser.add_argument('--reverse', action='store_true')
    args = parser.parse_args()
    archive = args.archive.resolve()
    index = chain.load(archive / 'inputs.json')
    for name, expected in index['files'].items():
        if chain.digest(archive / name) != expected:
            raise ValueError(f'Frozen input changed: {name}')
    output = args.out.resolve()
    output.mkdir(parents=True, exist_ok=False)
    probe = output / 'probe'
    probe.mkdir()
    for name in chain.PROBE:
        shutil.copyfile(chain.TOOLS / name, probe / name)
    source = probe / 'RegionalPassReplay.cs.txt'
    text = source.read_text(encoding='utf-8-sig')
    anchor = '''                owners.Add(owner);
                chainOwners.Add(owner);'''
    if text.count(anchor) != 1:
        raise ValueError('Replay callback changed; review instrumentation before running')
    replacement = '''                bool firstCorruption = version == ChunkGenerator.RegionalCorruptionVersion && owners.Count == 0;
                ChunkCoord[] before = firstCorruption ? chainOwners.OrderBy(key => key.X).ThenBy(key => key.Y).ToArray() : Array.Empty<ChunkCoord>();
                bool fresh = owners.Add(owner);
                bool unionFresh = chainOwners.Add(owner);
                int domainOwners = regions.Width / geometry.Width * ((regions.Height + geometry.Height - 1) / geometry.Height);
                if (firstCorruption || fresh && owners.Count == domainOwners || unionFresh && chainOwners.Count == domainOwners)
                {
                    StackTrace stack = new(true);
                    object evidence = new {
                        version, owner = new {owner.X, owner.Y}, firstCorruption,
                        versionOwners = owners.Count, unionOwners = chainOwners.Count, domainOwners,
                        worldSurface = region.GetType().GetField("_worldSurface", Members).GetValue(region),
                        before = before.Select(key => new {key.X, key.Y}).ToArray(),
                        stack = stack.ToString(),
                        frames = stack.GetFrames().Select(frame => new {
                            method = frame.GetMethod().DeclaringType.FullName + "." + frame.GetMethod().Name,
                            ilOffset = frame.GetILOffset(), file = frame.GetFileName(), line = frame.GetFileLineNumber()
                        }).ToArray()
                    };
                    File.AppendAllText(Path.Combine(directory, "dependency-events.jsonl"), JsonSerializer.Serialize(evidence) + "\\n");
                }'''
    source.write_text(text.replace(anchor, replacement), encoding='utf-8')
    runner = probe / chain.PROBE[0]
    text = runner.read_text(encoding='utf-8-sig')
    anchor = "$subject = Join-Path $run 'TerrariaInfiniteWorld.dll'"
    if text.count(anchor) != 1:
        raise ValueError('Replay packaging changed; review symbol copying before running')
    text = text.replace(anchor, anchor + '''
$symbols = [IO.Path]::ChangeExtension($assembly, '.pdb')
if (Test-Path -LiteralPath $symbols) { Copy-Item -LiteralPath $symbols -Destination (Join-Path $run 'TerrariaInfiniteWorld.pdb') }''')
    runner.write_text(text, encoding='utf-8')
    manifest = dict(inputs=chain.digest(archive / 'inputs.json'), identity=index['identity'],
                    first=index['first'], last=index['last'], x=args.x, y=args.y, reverse=args.reverse,
                    production=chain.digest(args.dll), sourceProbe={name: chain.digest(chain.TOOLS / name) for name in chain.PROBE},
                    auditProbe={name: chain.digest(probe / name) for name in chain.PROBE},
                    scope='Unmodified production; dependency stack capture adds diagnostic timing overhead.')
    chain.save(output / 'audit-inputs.json', manifest)
    command = [shutil.which('pwsh') or shutil.which('powershell'), '-NoProfile', '-ExecutionPolicy', 'Bypass',
               '-File', str(runner), '-ProductionAssembly', str(args.dll.resolve()), '-NativeDirectory', str(archive),
               '-FormalSeedDirectory', str(archive), '-OutputDirectory', str(output / 'replay'),
               '-SampleFirstTwoOwners', '-OwnerX', str(args.x), '-LowerOwnerY', str(args.y),
               '-First', str(index['first']), '-Last', str(index['last'])]
    if args.reverse:
        command.append('-Reverse')
    subprocess.run(command, check=True)
    events = [json.loads(line) for line in (output / 'replay/dependency-events.jsonl').read_text().splitlines()]
    first = next(event for event in events if event['firstCorruption'])
    width = index['identity']['maxTilesX']
    surface = {(x, y) for x in range(width // 200) for y in range((first['worldSurface'] + 149) // 150)}
    prior = {(owner['X'], owner['Y']) for owner in first['before']}
    summary = dict(priorOwners=len(prior), mandatorySurfaceOwners=len(surface),
                   priorAndMandatorySurfaceOwners=len(prior | surface), domainOwners=first['domainOwners'],
                   firstFullUnion=next(event for event in events if event['unionOwners'] == event['domainOwners']),
                   scope='Lower bound of the existing extrema scan plus already observed inputs; excludes pre-Batch fields.')
    chain.save(output / 'closure.json', summary)
    print(json.dumps({key: value for key, value in summary.items() if key != 'firstFullUnion'}, ensure_ascii=False))


if __name__ == '__main__':
    main()
