// QA scripts refuse to run unless TRUEBALANCE_DATA_FOLDER is a folder that is not your real books.
// Start the backend with the same value. Mirrors HarnessGuard.cs in the backend tests.
import os from 'node:os';
import path from 'node:path';

const value = (process.env.TRUEBALANCE_DATA_FOLDER ?? '').trim();
const local = process.env.LOCALAPPDATA || path.join(os.homedir(), '.local', 'share');
const normal = (folder) => (path.resolve(folder) + path.sep).toLowerCase();

if (!path.isAbsolute(value) || normal(value).startsWith(normal(path.join(local, 'TrueBalance')))) {
  console.error('Refusing to run: set TRUEBALANCE_DATA_FOLDER to a full path of a throwaway folder, not your real data folder.');
  process.exit(1);
}
