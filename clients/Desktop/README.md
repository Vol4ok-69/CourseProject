# NetScope Desktop – GitHub-inspired UI concept

React + TypeScript + Vite frontend concept. The layout borrows familiar GitHub repository interaction patterns: global header and search, repository title and visibility, horizontal repository tabs, branch selector, commit summary, file browser, README preview, and compact repository sidebar. Domain-specific areas map those patterns to NetScope analyses, findings, and rules.

## Run

```powershell
npm install
npm run dev -- --host 0.0.0.0
```

Open `http://127.0.0.1:5173/`.

## Build

```powershell
npm run build
```

## Current scope

This is a UI prototype with local fixture data. It does not call NetScope API or GitHub. Connect API operations and replace fixtures in a later integration step. UI status labels describe sample project and analysis records, not backend connectivity.
