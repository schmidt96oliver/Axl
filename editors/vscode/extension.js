// @ts-check
'use strict';

const vscode = require('vscode');
const { spawn } = require('node:child_process');
const { LanguageClient } = require('vscode-languageclient/node');

// Hard-coded like BaseLibProject.PathName: this extension only ever runs on this machine.
const repoRoot = 'C:\\Users\\schmi\\Source\\Axl';
const serverExe = `${repoRoot}\\artifacts\\lsp\\AxlLsp.exe`;
const deployScript = `${repoRoot}\\deploy-lsp.ps1`;
const compilerProject = `${repoRoot}\\src\\AxlCompiler`;

/** @type {LanguageClient} */
let client;

/** @type {vscode.OutputChannel} */
let deployOutput;

const mirScheme = 'axl-mir';

/** Marks our run tasks, so a run that is still going can be found again among all of VSCode's tasks. */
const runTaskType = 'axl-run';

/** Fired with an axl-mir: URI; VSCode then calls provideTextDocumentContent for it again. */
const mirChanged = new vscode.EventEmitter();

/** Turns an axl-mir: URI back into a request for the server. */
const mirProvider = {
    onDidChange: mirChanged.event,

    /** @param {vscode.Uri} uri */
    async provideTextDocumentContent(uri) {
        const query = new URLSearchParams(uri.query);
        const mir = await client.sendRequest('axl/mir', {
            textDocument: { uri: query.get('source') },
            position: { 
                line: Number(query.get('line')), 
                character: Number(query.get('character')),
             },
            kind: Number(query.get('kind')),
        });
        return mir ?? '// No MIR here.';
    },
};

/**
 * Called by the code action with (uri, line, character), or from the palette with no arguments.
 * @param {string} [sourceUri]
 * @param {number} [line]
 * @param {number} [character]
 * @param {number} [kind]
 */
async function showMir(sourceUri, line, character, kind) {
    const editor = vscode.window.activeTextEditor;
    sourceUri ??= editor?.document.uri.toString();
    line ??= editor?.selection.active.line;
    character ??= editor?.selection.active.character;
    if (sourceUri === undefined || line === undefined || character === undefined) {
        return;
    }

    // The server spells it file:///c:/…, VSCode file:///c%3A/…. Using VSCode's spelling everywhere means
    // the same spot opened via code action or palette is the same MIR document, not two tabs.
    sourceUri = vscode.Uri.parse(sourceUri).toString();

    const fileName = sourceUri.split('/').pop();
    const query = new URLSearchParams({
        source: sourceUri, 
        line: String(line), 
        character: String(character),
        kind: String(kind),
    });
    const mirUri = vscode.Uri.from({ scheme: mirScheme, path: `/${fileName}.mir`, query: query.toString() });

    const doc = await vscode.workspace.openTextDocument(mirUri);
    await vscode.window.showTextDocument(doc, { viewColumn: vscode.ViewColumn.Beside, preview: true });
}

/** Makes VSCode re-fetch every open MIR document. Closed ones are skipped, so they cost nothing. */
function refreshOpenMir() {
    for (const doc of vscode.workspace.textDocuments) {
        if (doc.uri.scheme === mirScheme) {
            mirChanged.fire(doc.uri);
        }
    }
}

/** @type {NodeJS.Timeout | undefined} */
let mirRefreshTimer;

/**
 * Refreshes all open MIR documents after an edit to any Axl document, not just their own source:
 * changing a struct or fun in one file can change the MIR of another.
 * @param {vscode.TextDocumentChangeEvent} e
 */
function onDocumentChanged(e) {
    // Only Axl sources: MIR documents and output channels fire this too, and refreshing on those would loop.
    // No content changes means only the dirty flag flipped, e.g. on save.
    const isAxl = e.document.languageId === 'axl' || e.document.languageId === 'taxl';
    if (!isAxl || e.contentChanges.length === 0) {
        return;
    }

    // Debounced, so typing a word asks the server once instead of once per letter.
    clearTimeout(mirRefreshTimer);
    mirRefreshTimer = setTimeout(refreshOpenMir, 150);
}

const serverOutput = vscode.window.createOutputChannel('Axl Language Server', { log: true });

/**
 * Called once, the first time an .axl/.taxl file is opened or the reload command is run.
 * @param {vscode.ExtensionContext} context
 */
async function activate(context) {
    deployOutput = vscode.window.createOutputChannel('Axl Deploy');

    client = new LanguageClient(
        'axl',                  // id: prefix for settings, e.g. "axl.trace.server": "verbose"
        'Axl Language Server',  // name: title of the server's Output channel
        { command: serverExe }, // server: spawned as a child process, talks LSP over stdin/stdout
        { 
            documentSelector: [{ language: 'axl' }, { language: 'taxl' }],
            // Our own, because the client disposes its own channel on stop, and the next one shows the whole log file again.
            outputChannel: serverOutput,
        },
    );

    context.subscriptions.push(
        deployOutput,
        serverOutput,
        client,
        vscode.commands.registerCommand('axl.reloadLanguageServer', reloadLanguageServer),
        mirChanged,
        vscode.workspace.registerTextDocumentContentProvider(mirScheme, mirProvider),
        vscode.commands.registerCommand('axl.showMir', showMir),
        vscode.commands.registerCommand('axl.run', runFile),
        vscode.workspace.onDidChangeTextDocument(onDocumentChanged),
    );

    await client.start();
}

async function reloadLanguageServer() {
    await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Notification, title: 'Axl: Building and deploying language server…' },
        async () => {
            // The running server keeps its DLLs in artifacts/lsp locked, so it has to go before the copy.
            if (client.isRunning()) {
                await client.stop();
            }

            const exitCode = await runDeployScript();

            // Start again either way: if the build failed, the script never copied, so the old server is still intact.
            await client.start();

            // Open MIR tabs still show what the previous server produced.
            refreshOpenMir();

            if (exitCode !== 0) {
                const choice = await vscode.window.showErrorMessage(
                    `Axl: deploy-lsp.ps1 failed (exit code ${exitCode}). Still running the previous server.`,
                    'Show Output',
                );
                if (choice === 'Show Output') {
                    deployOutput.show();
                }
            }
        },
    );
}

/**
 * Runs deploy-lsp.ps1 and streams its output into the "Axl Deploy" channel.
 * @returns {Promise<number>} the script's exit code
 */
function runDeployScript() {
    deployOutput.clear();
    return new Promise(resolve => {
        const ps = spawn(
            'powershell.exe',
            ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', deployScript],
            { cwd: repoRoot, windowsHide: true },
        );
        ps.stdout.on('data', chunk => deployOutput.append(chunk.toString()));
        ps.stderr.on('data', chunk => deployOutput.append(chunk.toString()));
        ps.on('error', err => {
            deployOutput.appendLine(String(err));
            resolve(-1);
        });
        ps.on('close', code => resolve(code ?? -1));
    });
}

/** Saves the active file, then builds the compiler and runs the file with it. Replaces a run that is still going. */
async function runFile() {
    const document = vscode.window.activeTextEditor?.document;
    if (document?.languageId !== 'axl' && document?.languageId !== 'taxl') {
        return;
    }
    if (document.isDirty && !await document.save()) {
        return;
    }

    await stopRunningFile();

    // `dotnet run` builds first, and doesn't run anything if that fails.
    const task = new vscode.Task(
        { type: runTaskType },
        vscode.TaskScope.Global,
        'Run',
        'Axl',
        new vscode.ProcessExecution(
            'dotnet',
            ['run', '--project', compilerProject, '--', 'run', document.uri.fsPath],
            { cwd: repoRoot }, // so that global.json picks the SDK
        ),
    );
    // Keeping focus in the editor lets F5 work again right away: its keybinding only applies there.
    task.presentationOptions = { focus: false, clear: true };
    await vscode.tasks.executeTask(task);
}

/** An endless program would otherwise keep AxlCompiler.exe locked, and the next build would fail. */
async function stopRunningFile() {
    const isRun = (/** @type {vscode.TaskExecution} */ e) => e.task.definition.type === runTaskType;
    const running = vscode.tasks.taskExecutions.find(isRun);
    if (running === undefined) {
        return;
    }

    await new Promise(resolve => {
        const subscription = vscode.tasks.onDidEndTask(e => {
            if (isRun(e.execution)) {
                subscription.dispose();
                resolve(undefined);
            }
        });
        running.terminate();
    });
}

async function deactivate() {
    if (client?.isRunning()) {
        await client.stop();
    }
}

module.exports = { activate, deactivate };