import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';
import express from 'express';
import JSZip from 'jszip';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

const SOLUTION_ROOT = path.resolve(__dirname, 'ApexPrintStudio');
const PORT = Number(process.env.PORT) || 3000;
const IS_PROD = process.env.NODE_ENV === 'production';

interface TreeNode {
  name: string;
  path: string;
  type: 'file' | 'directory';
  size?: number;
  language?: string;
  children?: TreeNode[];
}

function detectLanguage(fileName: string): string {
  const ext = path.extname(fileName).toLowerCase();
  switch (ext) {
    case '.cs':
      return 'csharp';
    case '.xaml':
    case '.csproj':
    case '.manifest':
      return 'xml';
    case '.md':
      return 'markdown';
    case '.sln':
      return 'plaintext';
    default:
      return 'plaintext';
  }
}

function scanDirectory(dirPath: string, relativeBase = ''): TreeNode[] {
  if (!fs.existsSync(dirPath)) return [];
  const entries = fs.readdirSync(dirPath, { withFileTypes: true });
  const nodes: TreeNode[] = [];

  for (const entry of entries) {
    if (entry.name.startsWith('.') || entry.name === 'bin' || entry.name === 'obj') continue;
    const fullPath = path.join(dirPath, entry.name);
    const relPath = relativeBase ? `${relativeBase}/${entry.name}` : entry.name;

    if (entry.isDirectory()) {
      nodes.push({
        name: entry.name,
        path: relPath,
        type: 'directory',
        children: scanDirectory(fullPath, relPath),
      });
    } else if (entry.isFile()) {
      const stat = fs.statSync(fullPath);
      nodes.push({
        name: entry.name,
        path: relPath,
        type: 'file',
        size: stat.size,
        language: detectLanguage(entry.name),
      });
    }
  }

  return nodes.sort((a, b) => {
    if (a.type !== b.type) return a.type === 'directory' ? -1 : 1;
    return a.name.localeCompare(b.name);
  });
}

function countFiles(nodes: TreeNode[]): { files: number; totalBytes: number } {
  let files = 0;
  let totalBytes = 0;
  for (const n of nodes) {
    if (n.type === 'file') {
      files += 1;
      totalBytes += n.size ?? 0;
    } else if (n.children) {
      const sub = countFiles(n.children);
      files += sub.files;
      totalBytes += sub.totalBytes;
    }
  }
  return { files, totalBytes };
}

function addDirectoryToZip(zip: JSZip, dirPath: string, zipFolderPrefix: string): void {
  const entries = fs.readdirSync(dirPath, { withFileTypes: true });
  for (const entry of entries) {
    if (entry.name.startsWith('.') || entry.name === 'bin' || entry.name === 'obj') continue;
    const fullPath = path.join(dirPath, entry.name);
    const zipEntryPath = `${zipFolderPrefix}/${entry.name}`;
    if (entry.isDirectory()) {
      addDirectoryToZip(zip, fullPath, zipEntryPath);
    } else if (entry.isFile()) {
      zip.file(zipEntryPath, fs.readFileSync(fullPath));
    }
  }
}

function resolveSafeSolutionPath(requestedRelPath: string): string | null {
  if (!requestedRelPath || typeof requestedRelPath !== 'string') return null;
  const normalized = path.normalize(requestedRelPath).replace(/^(\.\.(\/|\\|$))+/, '');
  const resolved = path.resolve(SOLUTION_ROOT, normalized);
  if (!resolved.startsWith(SOLUTION_ROOT + path.sep)) return null;
  return resolved;
}

async function startServer() {
  const app = express();
  app.use(express.json());

  app.get('/api/solution/tree', (_req, res) => {
    try {
      const tree = scanDirectory(SOLUTION_ROOT);
      const summary = countFiles(tree);
      res.json({
        name: 'ApexPrintStudio',
        fileCount: summary.files,
        totalBytes: summary.totalBytes,
        tree,
      });
    } catch (err) {
      console.error('Failed to read solution tree:', err);
      res.status(500).json({ error: 'Unable to read ApexPrintStudio source tree.' });
    }
  });

  app.get('/api/solution/file', (req, res) => {
    const relPath = String(req.query.path ?? '');
    const safePath = resolveSafeSolutionPath(relPath);
    if (!safePath || !fs.existsSync(safePath) || !fs.statSync(safePath).isFile()) {
      res.status(404).json({ error: 'Requested source file not found.' });
      return;
    }

    try {
      const content = fs.readFileSync(safePath, 'utf-8');
      res.json({
        path: relPath,
        name: path.basename(safePath),
        language: detectLanguage(safePath),
        size: Buffer.byteLength(content, 'utf-8'),
        content,
      });
    } catch (err) {
      console.error('Failed to read solution file:', err);
      res.status(500).json({ error: 'Unable to read source file.' });
    }
  });

  app.get('/api/solution/download', async (_req, res) => {
    try {
      if (!fs.existsSync(SOLUTION_ROOT)) {
        res.status(404).json({ error: 'ApexPrintStudio solution folder is missing.' });
        return;
      }

      const zip = new JSZip();
      addDirectoryToZip(zip, SOLUTION_ROOT, 'ApexPrintStudio');
      const buffer = await zip.generateAsync({
        type: 'nodebuffer',
        compression: 'DEFLATE',
        compressionOptions: { level: 6 },
      });

      res.setHeader('Content-Type', 'application/zip');
      res.setHeader('Content-Disposition', 'attachment; filename="ApexPrintStudio-NET10-WPF.zip"');
      res.setHeader('Content-Length', String(buffer.length));
      res.send(buffer);
    } catch (err) {
      console.error('Failed to package zip:', err);
      res.status(500).json({ error: 'Failed to create solution archive.' });
    }
  });

  if (!IS_PROD) {
    const { createServer: createViteServer } = await import('vite');
    const vite = await createViteServer({
      server: { middlewareMode: true },
      appType: 'spa',
    });
    app.use(vite.middlewares);
  } else {
    const distDir = path.resolve(__dirname, 'dist');
    app.use(express.static(distDir));
    app.get('*', (_req, res) => {
      res.sendFile(path.join(distDir, 'index.html'));
    });
  }

  app.listen(PORT, '0.0.0.0', () => {
    console.log(`Apex Print Studio listening on http://localhost:${PORT}`);
  });
}

startServer().catch((err) => {
  console.error('Server boot failed:', err);
  process.exit(1);
});
