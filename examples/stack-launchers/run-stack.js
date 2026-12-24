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
    process.exit(code || 0);
}

for (const task of stack.tasks) {
    if (stopping) {
        break;
    }
    if (Array.isArray(task.skipIfCmdlineIncludes) && task.skipIfCmdlineIncludes.length > 0) {
        const existing = findMatchingPythonProcesses(task.skipIfCmdlineIncludes);
        if (existing.length > 0) {
            log('Компонент «' + task.name + '» уже запущен вне панели (PID: ' + existing.join(', ') +
                '). Новый экземпляр не создаю; панель остановит только запущенные ею процессы.');
            continue;
        }
    }
    const taskEnv = Object.assign({}, process.env, task.env || {});
    log('Запуск компонента «' + task.name + '»: ' + task.command);
    let child;
    try {
        child = runShell(task.command, task.cwd, taskEnv);
    } catch (error) {
        stopAll(1, 'Компонент «' + task.name + '» не удалось создать: ' + error.message);
        break;
    }
    children.push(child);
    log('Компонент «' + task.name + '» запущен, PID оболочки: ' + child.pid);
    child.on('error', function (error) {
        stopAll(1, 'Ошибка компонента «' + task.name + '»: ' + error.message);
    });
    child.on('exit', function (code, signal) {
        const tail = signal ? ', сигнал ' + signal : '';
        stopAll(code || (signal ? 1 : 0), 'Компонент «' + task.name + '» завершился (код ' + code + tail + ')');
    });
}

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

    const poll = function () {
        if (stopping || ready) return;
        let remaining = readyPorts.length;
        const missing = [];
        for (const port of readyPorts) {
            probePort(port, function (ok) {
                if (!ok) missing.push(port);
                remaining--;
                if (remaining > 0 || stopping || ready) return;
                if (missing.length === 0) {
                    ready = true;
                    log('Все компоненты готовы, порты отвечают: ' + readyPorts.join(', '));
                    return;
                }
                if (Date.now() >= deadline) {
                    missing.sort(function (a, b) { return a - b; });
                    stopAll(1, 'Не все компоненты запустились за ' + Math.round(timeoutMs / 1000) +
                        ' с. Не отвечают порты: ' + missing.join(', '));
                    return;
                }
                setTimeout(poll, 500);
            });
        }
    };
    setTimeout(poll, 300);
}
