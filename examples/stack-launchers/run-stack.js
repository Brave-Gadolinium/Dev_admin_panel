'use strict';

/**
 * Внешний лаунчер для многокомпонентных проектов из панели «Пульт».
 * Не является частью проектов и не изменяет их код.
 *
 * Запуск:
 *   node run-stack.js <id-стека>
 *
 * Все дочерние процессы наследуют stdio лаунчера, поэтому их вывод попадает
 * в журнал панели напрямую. Если один компонент завершился, остальные
 * компоненты этого же стека останавливаются, а лаунчер возвращает ошибку.
 * Остановка из панели завершает всё дерево процессов средствами Job Object.
 *
 * Перед запуском лаунчер проверяет, что ожидаемые порты свободны: чужой
 * слушатель на нужном порту — это ошибка запуска, а не повод открыть чужой
 * веб-интерфейс. Готовность порта засчитывается, только если его слушает
 * процесс из дерева самого лаунчера (а для task.ports — потомок нужной задачи).
 */

const fs = require('fs');
const net = require('net');
const path = require('path');
const { spawn, spawnSync } = require('child_process');

const stacksPath = path.join(__dirname, 'stacks.json');
let stacks;
try {
    stacks = JSON.parse(fs.readFileSync(stacksPath, 'utf8'));
} catch (error) {
    console.error('[launcher] Не удалось прочитать stacks.json: ' + error.message);
    process.exit(2);
}

const id = process.argv[2];
const stack = stacks[id];
if (!stack || !Array.isArray(stack.tasks) || stack.tasks.length === 0) {
    console.error('[launcher] Стек не найден или пуст: ' + String(id));
    process.exit(2);
}

const comspec = process.env.ComSpec || 'cmd.exe';
// Журнал владельца нужен только для восстановления после аварийного завершения
// самого лаунчера: по нему мы узнаём процессы, которые запустили ранее, и
// никогда не трогаем процессы, о которых этот стек не оставлял записи.
const statePath = path.join(__dirname, '.run-stack-' + encodeURIComponent(String(id)) + '.state.json');
const RUN_SNAPSHOT_MS = 30000;
const launchedAt = Date.now();
let ownerState = null;

function log(message) {
    console.log('[launcher] ' + message);
}

function runShell(command, cwd, env) {
    return spawn(comspec, ['/d', '/s', '/c', command], {
        cwd: cwd || stack.root,
        env: env || process.env,
        stdio: 'inherit',
        windowsHide: true,
    });
}

function isValidPort(port) {
    return Number.isInteger(port) && port > 0 && port <= 65535;
}

function taskPorts(task) {
    let raw = [];
    if (Array.isArray(task.ports)) raw = task.ports.slice();
    if (task.port !== undefined) raw.push(task.port);
    return raw.filter(isValidPort);
}

// Карта «ожидаемый порт -> индексы задач, которым он назначен».
// Назначение task.ports необязательно; readyPorts без назначения может
// обслуживаться любым процессом этого дерева.
function declaredPorts() {
    const result = new Map();
    const ready = Array.isArray(stack.readyPorts) ? stack.readyPorts : [];
    for (const port of ready) {
        if (!isValidPort(port)) {
            console.error('[launcher] Некорректный порт в readyPorts: ' + String(port));
            process.exit(2);
        }
        if (!result.has(port)) result.set(port, []);
    }
    stack.tasks.forEach(function (task, index) {
        for (const port of taskPorts(task)) {
            if (!result.has(port)) result.set(port, []);
            const owners = result.get(port);
            if (owners.indexOf(index) < 0) owners.push(index);
        }
    });
    return result;
}

// Слушающие TCP-сокеты Windows. Состояние в netstat может быть локализовано,
// поэтому берём только строки TCP, у которых удалённый порт равен нулю:
// это подключения на прослушивание (0.0.0.0:0 или [::]:0), а не клиентские.
function readListeningSockets() {
    if (process.platform !== 'win32') {
        throw new Error('проверка владельцев портов поддерживается только в Windows');
    }
    const result = spawnSync('netstat.exe', ['-ano'], {
        encoding: 'utf8',
        windowsHide: true,
        maxBuffer: 16 * 1024 * 1024,
    });
    if (result.error) throw result.error;
    if (result.status !== 0) throw new Error('netstat завершился с кодом ' + result.status);
    const sockets = [];
    for (const raw of String(result.stdout || '').split(/\r?\n/)) {
        const line = raw.trim();
        if (!/^TCP\s+/i.test(line)) continue;
        const parts = line.split(/\s+/);
        if (parts.length < 5) continue;
        const local = parts[1];
        const foreign = parts[2];
        const localPort = Number(local.slice(local.lastIndexOf(':') + 1));
        const foreignPort = Number(foreign.slice(foreign.lastIndexOf(':') + 1));
        const pid = Number(parts[parts.length - 1]);
        if (!isValidPort(localPort) || !Number.isInteger(pid) || pid <= 0) continue;
        if (foreignPort !== 0) continue;
        sockets.push({ port: localPort, pid: pid, address: local });
    }
    return sockets;
}

function readProcessTable() {
    if (process.platform !== 'win32') {
        throw new Error('проверка дерева процессов поддерживается только в Windows');
    }
    const script = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8; " +
        'Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name,CommandLine,' +
        "@{Name='Created';Expression={ if ($_.CreationDate) { $_.CreationDate.ToUniversalTime().ToString('o') } else { '' } }} | ConvertTo-Json -Compress";
    const encoded = Buffer.from(script, 'utf16le').toString('base64');
    const result = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-EncodedCommand', encoded], {
        encoding: 'utf8',
        windowsHide: true,
        maxBuffer: 16 * 1024 * 1024,
    });
    if (result.error) throw result.error;
    if (result.status !== 0) throw new Error('PowerShell завершился с кодом ' + result.status);
    const text = String(result.stdout || '').replace(/^\uFEFF/, '').trim();
    if (!text) return new Map();
    let parsed = JSON.parse(text);
    if (!Array.isArray(parsed)) parsed = [parsed];
    const table = new Map();
    for (const row of parsed) {
        const pid = Number(row.ProcessId);
        if (!Number.isInteger(pid)) continue;
        table.set(pid, {
            pid: pid,
            parentPid: Number(row.ParentProcessId),
            name: String(row.Name || ''),
            commandLine: String(row.CommandLine || ''),
            created: Date.parse(row.Created) || 0,
        });
    }
    return table;
}

// PID входит в дерево процессов с корнем ancestorPid (включительно).
function isDescendant(pid, ancestorPid, table) {
    let current = pid;
    const seen = new Set();
    while (current && current !== ancestorPid) {
        if (seen.has(current)) return false;
        seen.add(current);
        const entry = table.get(current);
        if (!entry) return false;
        current = entry.parentPid;
    }
    return current === ancestorPid;
}

function findMatchingPythonProcesses(patterns) {
    if (!Array.isArray(patterns) || patterns.length === 0 || process.platform !== 'win32') {
        return [];
    }
    const conditions = patterns.map(function (part) {
        return "$_.CommandLine -like '*" + String(part).replace(/'/g, "''") + "*'";
    }).join(' -and ');
    const script = "$ErrorActionPreference='SilentlyContinue'; " +
        "Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^python(w)?\\.exe$' -and " +
        conditions + " } | ForEach-Object { $_.ProcessId }";
    const encoded = Buffer.from(script, 'utf16le').toString('base64');
    const result = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-EncodedCommand', encoded], {
        encoding: 'utf8',
        windowsHide: true,
    });
    if (result.error || result.status !== 0 || !result.stdout) {
        return [];
    }
    return result.stdout.split(/\r?\n/).map(function (line) {
        return line.trim();
    }).filter(Boolean);
}

function writeOwnerState() {
    if (!ownerState) return;
    const temp = statePath + '.' + process.pid + '.tmp';
    try {
        fs.writeFileSync(temp, JSON.stringify(ownerState, null, 2));
        fs.renameSync(temp, statePath);
    } catch (error) {
        try { fs.unlinkSync(temp); } catch (ignored) { /* временный файл мог не создаться */ }
        console.error('[launcher] Не удалось сохранить журнал запущенных компонентов: ' + error.message);
    }
}

function removeOwnerState() {
    if (ownerState === null) return;
    ownerState = null;
    try { fs.unlinkSync(statePath); } catch (ignored) { /* журнала уже нет */ }
}

function saveRoot(child, task, taskIndex) {
    if (!ownerState || !child || !child.pid) return;
    ownerState.roots.push({
        pid: child.pid,
        taskIndex: taskIndex,
        startedAt: Date.now(),
    });
    writeOwnerState();
}

function isPidAlive(pid) {
    if (!Number.isInteger(pid) || pid <= 0) return false;
    try {
        process.kill(pid, 0);
        return true;
    } catch (error) {
        return error && error.code === 'EPERM';
    }
}

// Процесс лаунчера живёт под node.exe и содержит в командной строке имя скрипта
// и id стека. Проверяем оба признака, чтобы случайно совпавший PID не считался
// работающим экземпляром.
function isLauncherProcess(entry, savedState) {
    if (!entry || !/^node(w)?\.exe$/i.test(entry.name)) return false;
    const commandLine = String(entry.commandLine || '').toLowerCase();
    return commandLine.indexOf('run-stack.js') >= 0 && commandLine.indexOf(String(id).toLowerCase()) >= 0 &&
        Math.abs(entry.created - savedState.launcherStartedAt) <= RUN_SNAPSHOT_MS;
}

// Корневая оболочка задачи создаётся лаунчером напрямую: сверяем имя, родителя
// и время создания. Это защищает от повторного использования PID после сбоя.
function isOwnedShell(entry, state, root) {
    return Boolean(entry) && /^cmd\.exe$/i.test(entry.name) &&
        entry.parentPid === state.launcherPid &&
        Math.abs(entry.created - root.startedAt) <= RUN_SNAPSHOT_MS;
}

function collectDescendants(table, rootPid, startedAt) {
    const result = [];
    for (const entry of table.values()) {
        if (entry.pid === process.pid || entry.pid === rootPid) continue;
        if (entry.created && entry.created < startedAt - 2000) continue;
        if (isDescendant(entry.pid, rootPid, table)) result.push(entry.pid);
    }
    return result;
}

function waitForExit(pids, timeoutMs) {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
        if (!pids.some(isPidAlive)) return true;
        Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 50);
    }
    return !pids.some(isPidAlive);
}

function cleanupPreviousOwner() {
    let saved;
    try {
        saved = JSON.parse(fs.readFileSync(statePath, 'utf8'));
    } catch (error) {
        if (error && error.code === 'ENOENT') return;
        log('Журнал прошлого запуска повреждён — удаляю его, процессы не трогаю.');
        try { fs.unlinkSync(statePath); } catch (ignored) { /* уже удалён */ }
        return;
    }
    if (!saved || saved.version !== 1 || String(saved.stackId) !== String(id) ||
        !Number.isInteger(saved.launcherPid) || !Array.isArray(saved.roots)) {
        log('Журнал прошлого запуска имеет неизвестный формат — удаляю его, процессы не трогаю.');
        try { fs.unlinkSync(statePath); } catch (ignored) { /* уже удалён */ }
        return;
    }
    let table;
    try {
        table = readProcessTable();
    } catch (error) {
        console.error('[launcher] Не удалось проверить прошлый запуск стека: ' + error.message + '. Запуск отменён.');
        process.exit(1);
    }
    const oldLauncher = table.get(saved.launcherPid);
    if (saved.launcherPid !== process.pid && isLauncherProcess(oldLauncher, saved)) {
        log('Стек «' + (stack.title || id) + '» уже запущен другим экземпляром лаунчера (PID ' + saved.launcherPid + ').');
        process.exit(1);
    }

    const liveRoots = [];
    const orphanRootPids = [];
    for (const root of saved.roots) {
        if (!root || !Number.isInteger(root.pid) || !Number.isFinite(root.startedAt)) continue;
        const entry = table.get(root.pid);
        if (!entry) {
            orphanRootPids.push(root);
        } else if (isOwnedShell(entry, saved, root)) {
            liveRoots.push(root.pid);
        }
        // PID занят другим процессом — это не наш корень и не повод трогать его дерево.
    }

    const topOrphans = new Set();
    for (const root of orphanRootPids) {
        const descendants = collectDescendants(table, root.pid, root.startedAt);
        const own = new Set(descendants);
        for (const pid of descendants) {
            const parentPid = table.get(pid).parentPid;
            if (!own.has(parentPid)) topOrphans.add(pid);
        }
    }
    const targets = liveRoots.slice();
    for (const pid of topOrphans) {
        if (targets.indexOf(pid) < 0) targets.push(pid);
    }
    if (targets.length > 0) {
        log('Найдены процессы прошлого запуска этого стека (PID: ' + targets.join(', ') +
            '). Останавливаю их перед новым запуском.');
        for (const pid of targets) {
            if (isPidAlive(pid)) killTree(pid);
        }
        if (!waitForExit(targets, 5000)) {
            console.error('[launcher] Не удалось остановить процессы прошлого запуска. Запуск отменён.');
            process.exit(1);
        }
        log('Процессы прошлого запуска остановлены.');
    }
    try { fs.unlinkSync(statePath); } catch (ignored) { /* уже удалён */ }
}

const expectedPorts = declaredPorts();

function preflightPorts() {
    if (expectedPorts.size === 0) return;
    let sockets;
    try {
        sockets = readListeningSockets();
    } catch (error) {
        console.error('[launcher] Не удалось проверить занятость портов: ' + error.message + '. Запуск отменён.');
        process.exit(1);
    }
    const occupied = new Map();
    for (const socket of sockets) {
        if (!expectedPorts.has(socket.port)) continue;
        if (!occupied.has(socket.port)) occupied.set(socket.port, new Set());
        occupied.get(socket.port).add(socket.pid);
    }
    if (occupied.size === 0) {
        log('Проверка портов пройдена: свободны ' + Array.from(expectedPorts.keys()).join(', '));
        return;
    }
    let table = null;
    try {
        table = readProcessTable();
    } catch (error) {
        // Имена процессов нужны только для диагностики; сам конфликт уже доказан.
    }
    const descriptions = [];
    for (const [port, pids] of occupied) {
        const owners = Array.from(pids).map(function (pid) {
            const entry = table ? table.get(pid) : null;
            return 'PID ' + pid + (entry && entry.name ? ' (' + entry.name + ')' : '');
        }).join(', ');
        descriptions.push('порт ' + port + ' — ' + owners);
    }
    console.error('[launcher] Не могу запустить стек «' + (stack.title || id) + '»: уже заняты порты, ' +
        descriptions.join('; ') + '. Освободите порты (остановите занявшие их программы) или измените настройки ' +
        'портов стека. Чужие процессы лаунчер не останавливает.');
    process.exit(1);
}

function describeForeignOwners(pids, table) {
    return Array.from(pids).map(function (pid) {
        const entry = table ? table.get(pid) : null;
        return 'PID ' + pid + (entry && entry.name ? ' (' + entry.name + ')' : '');
    }).join(', ');
}

cleanupPreviousOwner();
preflightPorts();

ownerState = {
    version: 1,
    stackId: id,
    launcherPid: process.pid,
    launcherStartedAt: launchedAt,
    roots: [],
};
writeOwnerState();

log('Запуск стека «' + (stack.title || id) + '»');

if (Array.isArray(stack.prepare)) {
    for (const step of stack.prepare) {
        log('Подготовка: ' + (step.label || step.command));
        const result = spawnSync(comspec, ['/d', '/s', '/c', step.command], {
            cwd: step.cwd || stack.root,
            stdio: 'inherit',
            windowsHide: true,
        });
        if (result.error) {
            console.error('[launcher] Ошибка подготовки: ' + result.error.message);
            process.exit(1);
        }
        if (result.status !== 0) {
            console.error('[launcher] Подготовка завершилась с кодом ' + result.status);
            process.exit(result.status || 1);
        }
    }
}

const children = [];
const taskChildren = new Map();
let stopping = false;

function killTree(pid) {
    try {
        spawnSync('taskkill.exe', ['/PID', String(pid), '/T', '/F'], {
            stdio: 'ignore',
            windowsHide: true,
        });
    } catch (error) {
        try {
            process.kill(pid);
        } catch (ignored) {
            // Процесс уже завершился.
        }
    }
}

function stopAll(code, reason) {
    if (stopping) {
        return;
    }
    stopping = true;
    log(reason + '. Останавливаю остальные компоненты стека.');
    for (const child of children) {
        if (child.exitCode === null && child.pid) {
            killTree(child.pid);
        }
    }
    removeOwnerState();
    process.exit(code || 0);
}

stack.tasks.forEach(function (task, taskIndex) {
    if (stopping) {
        return;
    }
    if (Array.isArray(task.skipIfCmdlineIncludes) && task.skipIfCmdlineIncludes.length > 0) {
        const existing = findMatchingPythonProcesses(task.skipIfCmdlineIncludes);
        if (existing.length > 0) {
            log('Компонент «' + task.name + '» уже запущен вне панели (PID: ' + existing.join(', ') +
                '). Новый экземпляр не создаю; панель остановит только запущенные ею процессы.');
            return;
        }
    }
    const taskEnv = Object.assign({}, process.env, task.env || {});
    log('Запуск компонента «' + task.name + '»: ' + task.command);
    let child;
    try {
        child = runShell(task.command, task.cwd, taskEnv);
    } catch (error) {
        stopAll(1, 'Компонент «' + task.name + '» не удалось создать: ' + error.message);
        return;
    }
    children.push(child);
    taskChildren.set(taskIndex, child);
    saveRoot(child, task, taskIndex);
    log('Компонент «' + task.name + '» запущен, PID оболочки: ' + child.pid);
    child.on('error', function (error) {
        stopAll(1, 'Ошибка компонента «' + task.name + '»: ' + error.message);
    });
    child.on('exit', function (code, signal) {
        const tail = signal ? ', сигнал ' + signal : '';
        stopAll(code || (signal ? 1 : 0), 'Компонент «' + task.name + '» завершился (код ' + code + tail + ')');
    });
});

const readyPorts = Array.isArray(stack.readyPorts) ? stack.readyPorts : [];
if (!stopping && readyPorts.length > 0) {
    const timeoutMs = Math.max(5, Number(stack.readyTimeoutSec) || 30) * 1000;
    const deadline = Date.now() + timeoutMs;
    let ready = false;

    const probePort = function (port, callback) {
        const socket = net.connect({ port: port, host: '127.0.0.1' });
        let finished = false;
        const finish = function (ok) {
            if (finished) return;
            finished = true;
            socket.destroy();
            callback(ok);
        };
        socket.setTimeout(900);
        socket.once('connect', function () { finish(true); });
        socket.once('timeout', function () { finish(false); });
        socket.once('error', function () { finish(false); });
    };

    const ownsPort = function (port, listenerPids, table) {
        const assignedTasks = expectedPorts.get(port) || [];
        if (assignedTasks.length > 0) {
            return assignedTasks.some(function (taskIndex) {
                const child = taskChildren.get(taskIndex);
                if (!child || !child.pid) return false;
                for (const pid of listenerPids) {
                    if (isDescendant(pid, child.pid, table)) return true;
                }
                return false;
            });
        }
        for (const pid of listenerPids) {
            if (isDescendant(pid, process.pid, table)) return true;
        }
        return false;
    };

    const finishPoll = function (results) {
        if (stopping || ready) return;
        const missing = results.filter(function (result) { return !result.ok; });
        if (missing.length === 0) {
            ready = true;
            log('Все компоненты готовы, порты отвечают и принадлежат этому стеку: ' + readyPorts.join(', '));
            return;
        }
        if (Date.now() >= deadline) {
            const details = missing.map(function (result) {
                return result.port + ' (' + result.reason + ')';
            }).join('; ');
            stopAll(1, 'Не все компоненты запустились за ' + Math.round(timeoutMs / 1000) + ' с: ' + details);
            return;
        }
        setTimeout(poll, 500);
    };

    const poll = function () {
        if (stopping || ready) return;
        let sockets;
        let table;
        try {
            sockets = readListeningSockets();
            table = readProcessTable();
        } catch (error) {
            const reason = 'не удалось проверить владельцев портов: ' + error.message;
            if (Date.now() >= deadline) {
                stopAll(1, 'Не все компоненты запустились за ' + Math.round(timeoutMs / 1000) +
                    ' с: ' + readyPorts.map(function (port) { return port + ' (' + reason + ')'; }).join('; '));
                return;
            }
            setTimeout(poll, 500);
            return;
        }
        const listenersByPort = new Map();
        for (const socket of sockets) {
            if (!listenersByPort.has(socket.port)) listenersByPort.set(socket.port, new Set());
            listenersByPort.get(socket.port).add(socket.pid);
        }
        const results = new Array(readyPorts.length);
        let remaining = readyPorts.length;
        const settle = function () {
            remaining--;
            if (remaining === 0) finishPoll(results);
        };
        readyPorts.forEach(function (port, index) {
            const listenerPids = listenersByPort.get(port) || new Set();
            if (listenerPids.size === 0) {
                results[index] = { port: port, ok: false, reason: 'порт ещё не прослушивается' };
                settle();
                return;
            }
            if (!ownsPort(port, listenerPids, table)) {
                results[index] = {
                    port: port,
                    ok: false,
                    reason: 'порт занят процессом вне этого стека: ' + describeForeignOwners(listenerPids, table),
                };
                settle();
                return;
            }
            probePort(port, function (ok) {
                results[index] = {
                    port: port,
                    ok: ok,
                    reason: ok ? '' : 'слушатель этого стека найден, но подключиться к порту не удалось',
                };
                settle();
            });
        });
    };
    setTimeout(poll, 300);
}
