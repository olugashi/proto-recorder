// Builds the folder that users copy to their computer. Usage: node build/package.mjs [win-x64|linux-x64]
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const runtime = process.argv[2] ?? 'win-x64';
if (!['win-x64', 'linux-x64'].includes(runtime)) {
  throw new Error(`Unknown runtime: ${runtime}`);
}

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const ui = join(root, 'src', 'recorder-ui');
const output = join(root, 'artifacts', 'ProtoRecorder');
const run = (command, args, cwd = root) =>
  execFileSync(command, args, { cwd, stdio: 'inherit', shell: process.platform === 'win32' && command === 'npm' });

rmSync(output, { recursive: true, force: true });
run('npm', ['ci'], ui);
run('npm', ['run', 'build'], ui);
run('dotnet', [
  'publish', 'src/Recorder.Host', '--configuration', 'Release', '--runtime', runtime, '--self-contained',
  '-p:Desktop=true', '-p:DebugType=none',
  // Without this, .NET needs the ICU libraries, which a small Linux does not have.
  ...(runtime.startsWith('linux') ? ['-p:InvariantGlobalization=true'] : []), '--output', output,
]);
copyFileSync(join(root, 'LICENSE'), join(output, 'LICENSE'));

// The licenses require their text in every copy.
const licenses = join(output, 'licenses');
mkdirSync(licenses);
const sdk = realpathSync(execFileSync('dotnet', ['--list-sdks'], { encoding: 'utf8' }).match(/\[(.*)[\\/]sdk\]/)[1]);
copyFileSync(join(sdk, 'LICENSE.txt'), join(licenses, 'dotnet.txt'));
copyFileSync(join(sdk, 'ThirdPartyNotices.txt'), join(licenses, 'dotnet-third-party.txt'));
copyFileSync(join(root, 'LICENSE'), join(licenses, 'Apache-2.0.txt'));

const list = [];
const packages = process.env.NUGET_PACKAGES ?? join(homedir(), '.nuget', 'packages');
const { libraries } = JSON.parse(readFileSync(join(output, 'ProtoRecorder.deps.json'), 'utf8'));
for (const [id] of Object.entries(libraries).filter(([, library]) => library.type === 'package')) {
  const [name, version] = id.toLowerCase().split('/');
  const nuspec = readFileSync(join(packages, name, version, `${name}.nuspec`), 'utf8');
  const license = nuspec.match(/<license type="expression">([^<]*)/)?.[1];
  // The packages contain no text, only its name. "A OR B" lets us choose.
  const text = (license ?? '').split(' OR ').find((l) => l === 'Apache-2.0' || existsSync(join(root, 'build', 'licenses', `${l}.txt`)));
  if (!text) {
    throw new Error(`No license text for ${id}: ${license}. Add it to build/licenses.`);
  }

  if (text !== 'Apache-2.0') {
    copyFileSync(join(root, 'build', 'licenses', `${text}.txt`), join(licenses, `${text}.txt`));
  }

  list.push(`${id}: ${text}.txt. ${nuspec.match(/<copyright>([^<]*)/)?.[1] ?? ''}`.trim());
}

const lock = JSON.parse(readFileSync(join(ui, 'package-lock.json'), 'utf8')).packages;
for (const [path, entry] of Object.entries(lock).filter(([path, entry]) => path && !entry.dev && existsSync(join(ui, path)))) {
  const name = path.slice(path.lastIndexOf('node_modules/') + 'node_modules/'.length);
  const file = readdirSync(join(ui, path)).find((f) => /^licen[sc]e/i.test(f));
  const target = `npm-${name.replaceAll('/', '-')}.txt`;
  if (file) {
    copyFileSync(join(ui, path, file), join(licenses, target));
  }

  list.push(`${name}/${entry.version}: ${file ? target : `${entry.license === 'MIT' ? 'MIT.txt' : entry.license}. ${entry.resolved}`}`);
}

writeFileSync(join(licenses, 'README.txt'), `proto-recorder contains .NET (dotnet.txt) and this software:\n\n${list.sort().join('\n')}\n`);
console.log(`The package is ready: ${output}`);
