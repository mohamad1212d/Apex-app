import React, { useEffect, useMemo, useState } from 'react';
import {
  Check,
  ChevronDown,
  ChevronRight,
  Copy,
  Download,
  FileCode2,
  Folder,
  FolderOpen,
  Search,
} from 'lucide-react';
import { SolutionTreeNode } from '../types/print';
import { formatBytes } from '../utils/layoutEngine';

interface SourceExplorerProps {
  onDownloadSolution: () => void;
}

interface LoadedFile {
  path: string;
  name: string;
  language: string;
  size: number;
  content: string;
}

export const SourceExplorer: React.FC<SourceExplorerProps> = ({ onDownloadSolution }) => {
  const [tree, setTree] = useState<SolutionTreeNode[]>([]);
  const [fileCount, setFileCount] = useState(0);
  const [totalBytes, setTotalBytes] = useState(0);
  const [loadingTree, setLoadingTree] = useState(true);
  const [treeError, setTreeError] = useState<string | null>(null);

  const [expandedDirs, setExpandedDirs] = useState<Set<string>>(
    () =>
      new Set([
        'ApexPrintStudio',
        'ApexPrintStudio/Models',
        'ApexPrintStudio/Printing',
        'ApexPrintStudio/ImageProcessing',
        'ApexPrintStudio/ViewModels',
        'ApexPrintStudio/Views',
        'ApexPrintStudio/Writer',
        'ApexPrintStudio/Writer/Models',
        'ApexPrintStudio/Writer/Services',
        'ApexPrintStudio/Writer/ViewModels',
        'ApexPrintStudio/Writer/Views',
      ])
  );
  const [selectedPath, setSelectedPath] = useState<string>('ApexPrintStudio/ApexPrintStudio.csproj');
  const [activeFile, setActiveFile] = useState<LoadedFile | null>(null);
  const [loadingFile, setLoadingFile] = useState(false);
  const [fileError, setFileError] = useState<string | null>(null);
  const [filterText, setFilterText] = useState('');
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    let active = true;
    setLoadingTree(true);
    fetch('/api/solution/tree')
      .then((res) => {
        if (!res.ok) throw new Error('Unable to load solution tree.');
        return res.json();
      })
      .then((data) => {
        if (!active) return;
        setTree(data.tree ?? []);
        setFileCount(data.fileCount ?? 0);
        setTotalBytes(data.totalBytes ?? 0);
        setTreeError(null);
      })
      .catch((err) => {
        if (!active) return;
        setTreeError(err.message);
      })
      .finally(() => {
        if (active) setLoadingTree(false);
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    if (!selectedPath) return;
    let active = true;
    setLoadingFile(true);
    setFileError(null);
    fetch(`/api/solution/file?path=${encodeURIComponent(selectedPath)}`)
      .then((res) => {
        if (!res.ok) throw new Error('File could not be loaded.');
        return res.json();
      })
      .then((data) => {
        if (!active) return;
        setActiveFile(data);
      })
      .catch((err) => {
        if (!active) return;
        setFileError(err.message);
        setActiveFile(null);
      })
      .finally(() => {
        if (active) setLoadingFile(false);
      });
    return () => {
      active = false;
    };
  }, [selectedPath]);

  const toggleDir = (dirPath: string) => {
    setExpandedDirs((prev) => {
      const next = new Set(prev);
      if (next.has(dirPath)) next.delete(dirPath);
      else next.add(dirPath);
      return next;
    });
  };

  const filteredTree = useMemo(() => {
    const query = filterText.trim().toLowerCase();
    if (!query) return tree;

    const filterNodes = (nodes: SolutionTreeNode[]): SolutionTreeNode[] => {
      const result: SolutionTreeNode[] = [];
      for (const node of nodes) {
        if (node.type === 'file') {
          if (node.name.toLowerCase().includes(query) || node.path.toLowerCase().includes(query)) {
            result.push(node);
          }
        } else if (node.children) {
          const kids = filterNodes(node.children);
          if (kids.length > 0) {
            result.push({ ...node, children: kids });
          }
        }
      }
      return result;
    };

    return filterNodes(tree);
  }, [tree, filterText]);

  const handleCopy = async () => {
    if (!activeFile) return;
    try {
      await navigator.clipboard.writeText(activeFile.content);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Clipboard blocked in sandboxed frames
    }
  };

  const renderNodes = (nodes: SolutionTreeNode[], depth = 0): React.ReactNode => {
    return nodes.map((node) => {
      if (node.type === 'directory') {
        const isOpen = filterText.trim().length > 0 || expandedDirs.has(node.path);
        return (
          <div key={node.path}>
            <button
              type="button"
              onClick={() => toggleDir(node.path)}
              className="w-full flex items-center gap-1.5 px-2 py-1.5 text-left text-[12px] font-medium text-neutral-700 dark:text-neutral-300 hover:bg-neutral-200/70 dark:hover:bg-white/5 rounded-md transition-colors"
              style={{ paddingLeft: `${8 + depth * 12}px` }}
            >
              {isOpen ? (
                <ChevronDown className="w-3.5 h-3.5 shrink-0 text-neutral-400" />
              ) : (
                <ChevronRight className="w-3.5 h-3.5 shrink-0 text-neutral-400" />
              )}
              {isOpen ? (
                <FolderOpen className="w-3.5 h-3.5 shrink-0 text-blue-500" />
              ) : (
                <Folder className="w-3.5 h-3.5 shrink-0 text-blue-500/80" />
              )}
              <span className="truncate">{node.name}</span>
            </button>
            {isOpen && node.children && <div>{renderNodes(node.children, depth + 1)}</div>}
          </div>
        );
      }

      const isSelected = selectedPath === node.path;
      return (
        <button
          key={node.path}
          type="button"
          onClick={() => setSelectedPath(node.path)}
          className={`w-full flex items-center justify-between gap-2 px-2 py-1.5 text-left text-[12px] rounded-md transition-colors ${
            isSelected
              ? 'bg-blue-600/15 text-blue-700 dark:text-blue-300 font-medium'
              : 'text-neutral-600 dark:text-neutral-400 hover:bg-neutral-200/70 dark:hover:bg-white/5 hover:text-neutral-900 dark:hover:text-neutral-200'
          }`}
          style={{ paddingLeft: `${24 + depth * 12}px` }}
        >
          <span className="flex items-center gap-1.5 min-w-0">
            <FileCode2 className="w-3.5 h-3.5 shrink-0 opacity-70" />
            <span className="truncate">{node.name}</span>
          </span>
        </button>
      );
    });
  };

  return (
    <div className="flex-1 flex flex-col lg:flex-row min-h-0 overflow-hidden bg-neutral-100 dark:bg-[#121417]">
      {/* File Tree Sidebar */}
      <aside className="w-full lg:w-[290px] xl:w-[320px] shrink-0 flex flex-col border-b lg:border-b-0 lg:border-r border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20] max-h-[260px] lg:max-h-none">
        <div className="p-3.5 border-b border-neutral-200 dark:border-[#262B33] space-y-2.5">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">
              .NET 10 WPF Solution
            </h2>
            <span className="text-[11px] font-mono tabular-nums text-neutral-500 dark:text-neutral-400">
              {fileCount} files · {formatBytes(totalBytes)}
            </span>
          </div>

          <div className="relative">
            <Search className="w-3.5 h-3.5 text-neutral-400 absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={filterText}
              onChange={(e) => setFilterText(e.target.value)}
              placeholder="Filter source files…"
              className="w-full pl-8 pr-3 py-1.5 text-[12px] rounded-lg bg-neutral-100 dark:bg-[#121417] border border-neutral-200 dark:border-[#2C313A] text-neutral-900 dark:text-neutral-100 placeholder:text-neutral-400 focus:outline-none focus:border-blue-500"
            />
          </div>
        </div>

        <div className="flex-1 overflow-y-auto p-2">
          {loadingTree && (
            <p className="px-3 py-4 text-[12px] text-neutral-500">Loading solution files…</p>
          )}
          {treeError && (
            <p className="px-3 py-4 text-[12px] text-red-600 dark:text-red-400">{treeError}</p>
          )}
          {!loadingTree && !treeError && renderNodes(filteredTree)}
        </div>
      </aside>

      {/* Source Code Viewer */}
      <section className="flex-1 flex flex-col min-w-0 min-h-0">
        <div className="h-12 shrink-0 px-4 flex items-center justify-between gap-4 border-b border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20]">
          <div className="min-w-0 flex items-center gap-2 text-[12px]">
            <span className="font-mono text-neutral-800 dark:text-neutral-200 truncate">
              {activeFile?.path ?? selectedPath}
            </span>
            {activeFile && (
              <>
                <span aria-hidden="true" className="text-neutral-400">·</span>
                <span className="font-mono tabular-nums text-neutral-500 whitespace-nowrap shrink-0">
                  {formatBytes(activeFile.size)}
                </span>
              </>
            )}
          </div>

          <div className="flex items-center gap-2 shrink-0">
            <button
              type="button"
              onClick={handleCopy}
              disabled={!activeFile}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-neutral-50 dark:bg-[#21252C] text-neutral-700 dark:text-neutral-200 hover:bg-neutral-100 dark:hover:bg-[#2A2F38] disabled:opacity-45 transition-colors whitespace-nowrap shrink-0"
            >
              {copied ? <Check className="w-3.5 h-3.5 text-emerald-500" /> : <Copy className="w-3.5 h-3.5" />}
              {copied ? 'Copied' : 'Copy'}
            </button>
            <button
              type="button"
              onClick={onDownloadSolution}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-[12px] font-medium rounded-lg bg-blue-600 text-white hover:bg-blue-700 transition-colors whitespace-nowrap shrink-0"
            >
              <Download className="w-3.5 h-3.5" />
              Download ZIP
            </button>
          </div>
        </div>

        <div className="flex-1 overflow-auto bg-[#F9FAFB] dark:bg-[#0F1115] p-5">
          {loadingFile && (
            <p className="text-[13px] text-neutral-500 font-mono">Loading file contents…</p>
          )}
          {fileError && (
            <p className="text-[13px] text-red-600 dark:text-red-400">{fileError}</p>
          )}
          {!loadingFile && !fileError && activeFile && (
            <pre className="text-[12.5px] leading-[1.65] font-mono text-neutral-800 dark:text-[#D8DEE9] whitespace-pre overflow-x-auto tabular-nums">
              {activeFile.content.split('\n').map((line, i) => (
                <div key={i} className="flex">
                  <span className="w-11 shrink-0 select-none text-right pr-4 text-neutral-400 dark:text-neutral-600">
                    {i + 1}
                  </span>
                  <span className="flex-1">{line || ' '}</span>
                </div>
              ))}
            </pre>
          )}
        </div>
      </section>
    </div>
  );
};
