'use strict';

/*
 * Интеграционные проверки внешнего лаунчера стеков.
 * Запускают настоящие процессы Windows во временном каталоге и проверяют,
 * что чужой слушатель блокирует запуск, а собственный — засчитывается.
 */

const assert = require('assert');
const fs = require('fs');
const net = require('net');
const os = require('os');
const path = require('path');
const { spawn, spawnSync } = require('child_process');

const root = path.resolve(__dirname, '..');
const sourceLauncher = path.join(root, 'examples', 'stack-launchers', 'run-stack.js');
const realStacksPath = path.join(root, 'examples', 'stack-launchers', 'stacks.json');
const jobs = [];

function sleep(ms) {
    return new Promise(function (resolve) { setTimeout(resolve, ms); });
}

function quote(value) {
    return '"' + String(value) + '"';
}

// Команда для cmd.exe /d /s /c: если строка начинается с кавычки, внешние
// кавычки нужны, иначе /s срежет первую и последнюю кавычки всей команды.
function cmdJoin(program, args) {
    const parts = [program].concat(args).map(function (part) {
        const text = String(part);
        return /[\s"]/.test(text) ? quote(text) : text;
    });
    const line = parts.join(' ');
    return line.charAt(0) === '"' ? quote(line) : line;
}

function makeWorkdir(label) {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'pult-launcher-' + label + '-'));
    jobs.push(dir);
    fs.copyFileSync(sourceLauncher, path.join(dir, 'run-stack.js'));
    const serverPath = path.join(dir, 'server.js');
    fs.writeFileSync(serverPath,
        "'use strict';\n" +
        "const net = require('net');\n" +
        'const port = Number(process.argv[2]);\n' +
        "const server = net.createServer(function (socket) { socket.end(); });\n" +
        'server.on(\'error\', function (error) { console.error(error.message); process.exit(1); });\n' +
        "server.listen(port, '127.0.0.1', function () { console.log('fixture-server-ready ' + port); });\n" +
        'setInterval(function () {}, 1000);\n');
    return { dir: dir, serverPath: serverPath };
}

function writeStacks(dir, stacks) {
    fs.writeFileSync(path.join(dir, 'stacks.json'), JSON.stringify(stacks, null, 2));
}

function freePort() {
    return new Promise(function (resolve, reject) {
        const probe = net.createServer();
        probe.once('error', reject);
        probe.listen(0, '127.0.0.1', function () {
            const port = probe.address().port;
            probe.close(function () { resolve(port); });
        });
    });
}

function canConnect(port) {
    return new Promise(function (resolve) {
        const socket = net.connect({ port: port, host: '127.0.0.1' });
        let done = false;
        const finish = function (ok) {
            if (done) return;
            done = true;
            socket.destroy();
            resolve(ok);
        };
        socket.setTimeout(600);
        socket.once('connect', function () { finish(true); });
        socket.once('timeout', function () { finish(false); });
        socket.once('error', function () { finish(false); });
    });
}

function isAlive(pid) {
    if (!pid) return false;
    try {
        process.kill(pid, 0);
        return true;
    } catch (error) {
        return false;
    }
}

function killTree(pid) {
    if (!pid) return;
    spawnSync('taskkill.exe', ['/PID', String(pid), '/T', '/F'], { stdio: 'ignore', windowsHide: true });
}

async function waitFor(condition, timeoutMs, description) {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
        if (await condition()) return;
        await sleep(80);
    }
    throw new Error('ожидание истекло: ' + description);
}

async function startNodeServer(serverPath, port) {
    const child = spawn(process.execPath, [serverPath, String(port)], {
        stdio: ['ignore', 'pipe', 'pipe'],
        windowsHide: true,
    });
    let out = '';
    let err = '';
    child.stdout.on('data', function (chunk) { out += chunk.toString(); });
    child.stderr.on('data', function (chunk) { err += chunk.toString(); });
    await waitFor(function () { return out.indexOf('fixture-server-ready') >= 0 || child.exitCode !== null; },
        5000, 'тестовый сервер не начал слушать порт ' + port + ' ' + err);
    assert.strictEqual(child.exitCode, null, 'тестовый сервер завершился: ' + err);
    return child;
}

async function stopNodeServer(child) {
    if (!child || child.exitCode !== null) return;
    killTree(child.pid);
    await waitFor(function () { return child.exitCode !== null || !isAlive(child.pid); }, 4000, 'тестовый сервер не остановился');
}

function startLauncher(dir, id) {
    const child = spawn(process.execPath, [path.join(dir, 'run-stack.js'), id], {
        cwd: dir,
        stdio: ['ignore', 'pipe', 'pipe'],
        windowsHide: true,
    });
    const result = { child: child, out: '', err: '' };
    child.stdout.on('data', function (chunk) { result.out += chunk.toString(); });
    child.stderr.on('data', function (chunk) { result.err += chunk.toString(); });
    return result;
}

async function testForeignPreflight() {
    const work = makeWorkdir('foreign');
    const port = await freePort();
    const foreign = await startNodeServer(work.serverPath, port);
    const marker = path.join(work.dir, 'prepare-marker.txt');
    writeStacks(work.dir, {
        test: {
            title: 'Тестовый стек',
            root: work.dir,
            readyPorts: [port],
            readyTimeoutSec: 6,
            prepare: [{ label: 'маркер', cwd: work.dir, command: 'echo prepared> ' + quote(marker) }],
            tasks: [{ name: 'web', cwd: work.dir, command: cmdJoin(process.execPath, [work.serverPath, port]), ports: [port] }],
        },
    });
    try {
        const result = spawnSync(process.execPath, [path.join(work.dir, 'run-stack.js'), 'test'], {
            cwd: work.dir, encoding: 'utf8', timeout: 15000, windowsHide: true,
        });
        assert.strictEqual(result.error, undefined, 'лаунчер не запустился: ' + result.error);
        assert.strictEqual(result.status, 1, 'занятый порт должен давать код 1, stdout=' + result.stdout + ', stderr=' + result.stderr);
        assert(result.stderr.indexOf('порт ' + port) >= 0, 'в ошибке должен быть занятый порт: ' + result.stderr);
        assert(result.stderr.indexOf('PID ' + foreign.pid) >= 0, 'в ошибке должен быть PID чужого процесса: ' + result.stderr);
        assert.strictEqual(fs.existsSync(marker), false, 'prepare не должен выполняться при занятом порте');
        assert.strictEqual(result.stdout.indexOf('Запуск стека'), -1, 'задачи не должны запускаться при занятом порте');
        assert.strictEqual(isAlive(foreign.pid), true, 'лаунчер не должен останавливать чужой процесс');
    } finally {
        await stopNodeServer(foreign);
    }
}

async function testOwnReadyAndStop() {
    const work = makeWorkdir('ready');
    const port = await freePort();
    writeStacks(work.dir, {
        test: {
            title: 'Свой слушатель',
            root: work.dir,
            readyPorts: [port],
            readyTimeoutSec: 8,
            tasks: [{ name: 'web', cwd: work.dir, command: cmdJoin(process.execPath, [work.serverPath, port]), ports: [port] }],
        },
    });
    const run = startLauncher(work.dir, 'test');
    try {
        await waitFor(function () { return run.out.indexOf('Все компоненты готовы') >= 0 || run.child.exitCode !== null; },
            10000, 'собственный слушатель не был признан готовым: stdout=' + run.out + ', stderr=' + run.err);
        assert.strictEqual(run.child.exitCode, null, 'готовый стек не должен завершаться: ' + run.err);
        assert.strictEqual(await canConnect(port), true, 'порт готового стека должен отвечать');
        assert(run.out.indexOf('порты отвечают и принадлежат этому стеку') >= 0, 'нет пояснения о владельце порта: ' + run.out);
    } finally {
        killTree(run.child.pid);
    }
    await waitFor(function () { return run.child.exitCode !== null || !isAlive(run.child.pid); }, 4000, 'лаунчер не остановился');
    await waitFor(async function () { return !(await canConnect(port)) && !isAlive(run.child.pid); }, 4000, 'дочерний сервер остался на порту ' + port);
}

async function testRecoverOwnAfterCrash() {
    const work = makeWorkdir('recover');
    const port = await freePort();
    writeStacks(work.dir, {
        test: {
            title: 'Восстановление после сбоя',
            root: work.dir,
            readyPorts: [port],
            readyTimeoutSec: 8,
            tasks: [{ name: 'web', cwd: work.dir, command: cmdJoin(process.execPath, [work.serverPath, port]), ports: [port] }],
        },
    });
    const first = startLauncher(work.dir, 'test');
    const statePath = path.join(work.dir, '.run-stack-test.state.json');
    let second = null;
    try {
        await waitFor(function () { return first.out.indexOf('Все компоненты готовы') >= 0 || first.child.exitCode !== null; },
            10000, 'первый лаунчер не стал готовым: stdout=' + first.out + ', stderr=' + first.err);
        assert.strictEqual(first.child.exitCode, null, 'первый лаунчер завершился: ' + first.err);
        assert.strictEqual(fs.existsSync(statePath), true, 'лаунчер должен записать журнал запущенных компонентов');
        const saved = JSON.parse(fs.readFileSync(statePath, 'utf8'));
        assert(Array.isArray(saved.roots) && saved.roots.length === 1, 'в журнале должен быть корень задачи');

        // Имитируем аварийное завершение самого node-лаунчера: дочерние процессы
        // остаются жить и удерживать порт, как это произошло с «Чтением крипто».
        first.child.kill();
        await waitFor(function () { return first.child.exitCode !== null || !isAlive(first.child.pid); }, 4000, 'лаунчер не завершился по команде kill');
        // Убиваем и корневую оболочку без /T: её дочерний сервер остаётся сиротой
        // с указателем на уже несуществующий родительский PID.
        spawnSync('taskkill.exe', ['/PID', String(saved.roots[0].pid), '/F'], { stdio: 'ignore', windowsHide: true });
        await waitFor(async function () { return await canConnect(port); }, 4000, 'тестовый сервер должен пережить аварийное завершение лаунчера');

        second = startLauncher(work.dir, 'test');
        await waitFor(function () {
            return second.out.indexOf('Все компоненты готовы') >= 0 || second.child.exitCode !== null;
        }, 16000, 'повторный запуск не восстановился: stdout=' + second.out + ', stderr=' + second.err);
        assert.strictEqual(second.child.exitCode, null, 'повторный лаунчер завершился с ошибкой: ' + second.out + ' ' + second.err);
        assert(second.out.indexOf('процессы прошлого запуска') >= 0, 'лаунчер должен сообщить о восстановлении после сбоя: ' + second.out);
        assert(second.out.indexOf('Все компоненты готовы') >= 0, 'после восстановления стек должен быть готов: ' + second.out);
        assert.strictEqual(await canConnect(port), true, 'после восстановления порт должен отвечать');
    } finally {
        killTree(first.child.pid);
        if (second) killTree(second.child.pid);
    }
    await waitFor(async function () { return !(await canConnect(port)); }, 5000, 'тестовый сервер не остановлен после теста восстановления');
}

async function testForeignAfterPreflight() {
    const work = makeWorkdir('race');
    const port = await freePort();
    const sleeperPath = path.join(work.dir, 'sleeper.js');
    const ownPidPath = path.join(work.dir, 'own-task.pid');
    fs.writeFileSync(sleeperPath,
        "'use strict';\n" +
        "require('fs').writeFileSync(process.argv[2], String(process.pid));\n" +
        'setInterval(function () {}, 1000);\n');
    const preparePath = path.join(work.dir, 'prepare-foreign.js');
    const foreignPidPath = path.join(work.dir, 'foreign.pid');
    fs.writeFileSync(preparePath,
        "'use strict';\n" +
        "const fs = require('fs');\n" +
        "const net = require('net');\n" +
        "const { spawn } = require('child_process');\n" +
        'const serverPath = process.argv[2];\n' +
        'const port = Number(process.argv[3]);\n' +
        'const pidPath = process.argv[4];\n' +
        "const child = spawn(process.execPath, [serverPath, String(port)], { detached: true, stdio: 'ignore', windowsHide: true });\n" +
        'fs.writeFileSync(pidPath, String(child.pid));\n' +
        'child.unref();\n' +
        'const deadline = Date.now() + 4000;\n' +
        '(function probe() {\n' +
        "    const socket = net.connect({ port: port, host: '127.0.0.1' });\n" +
        "    socket.once('connect', function () { socket.destroy(); process.exit(0); });\n" +
        "    socket.once('error', function () { socket.destroy(); if (Date.now() > deadline) process.exit(1); setTimeout(probe, 80); });\n" +
        '})();\n');
    writeStacks(work.dir, {
        test: {
            title: 'Гонка портов',
            root: work.dir,
            readyPorts: [port],
            readyTimeoutSec: 1,
            prepare: [{ label: 'чужой захват порта', cwd: work.dir, command: cmdJoin(process.execPath, [preparePath, work.serverPath, port, foreignPidPath]) }],
            tasks: [{ name: 'web', cwd: work.dir, command: cmdJoin(process.execPath, [sleeperPath, ownPidPath]), ports: [port] }],
        },
    });
    const run = startLauncher(work.dir, 'test');
    let foreignPid = 0;
    try {
        await waitFor(function () { return run.child.exitCode !== null; }, 16000, 'ожидание тайм-аута готовности: ' + run.out + ' ' + run.err);
        assert(run.out.indexOf('Все компоненты готовы') < 0, 'чужой слушатель не должен считаться готовностью: ' + run.out);
        const all = run.out + run.err;
        assert(all.indexOf('Не все компоненты запустились') >= 0, 'должна быть ошибка тайм-аута: ' + all);
        assert(all.indexOf('порт занят процессом вне этого стека') >= 0, 'должна быть указана причина владельца: ' + all);
        assert(fs.existsSync(foreignPidPath), 'PID чужого процесса не сохранён');
        foreignPid = Number(fs.readFileSync(foreignPidPath, 'utf8').trim());
        assert(all.indexOf('PID ' + foreignPid) >= 0, 'в диагностике должен быть PID чужого процесса: ' + all);
        assert.strictEqual(isAlive(foreignPid), true, 'чужой процесс должен остаться жив');
        assert(fs.existsSync(ownPidPath), 'собственная задача не успела записать PID');
        const ownPid = Number(fs.readFileSync(ownPidPath, 'utf8').trim());
        await waitFor(function () { return !isAlive(ownPid); }, 4000, 'собственная задача должна быть остановлена после тайм-аута');
        assert.strictEqual(run.child.exitCode, 1, 'тайм-аут готовности должен давать код 1');
    } finally {
        killTree(run.child.pid);
        if (!foreignPid && fs.existsSync(foreignPidPath)) foreignPid = Number(fs.readFileSync(foreignPidPath, 'utf8').trim());
        killTree(foreignPid);
    }
}

function testRealStacksConfig() {
    const stacks = JSON.parse(fs.readFileSync(realStacksPath, 'utf8'));
    for (const [stackId, stack] of Object.entries(stacks)) {
        assert(Array.isArray(stack.tasks) && stack.tasks.length > 0, stackId + ': нет задач');
        const assigned = new Set();
        for (const task of stack.tasks) {
            for (const port of (Array.isArray(task.ports) ? task.ports : [])) assigned.add(port);
            if (task.port !== undefined) assigned.add(task.port);
        }
        for (const port of stack.readyPorts || []) {
            assert(assigned.has(port), stackId + ': readyPort ' + port + ' не назначен ни одной задаче; готовность нельзя проверить по владельцу');
        }
    }
    const print = stacks['print-honest-sign'];
    const backend = print.tasks.find(function (task) { return task.name === 'backend'; });
    const frontend = print.tasks.find(function (task) { return task.name === 'frontend'; });
    assert(backend && frontend, 'в стеке печати должны быть backend и frontend');
    assert.deepStrictEqual(backend.ports, [6501, 6502]);
    assert.deepStrictEqual(frontend.ports, [3000]);
    assert(backend.command.indexOf('3000') < 0, 'backend не должен занимать порт фронтенда 3000');
    assert(frontend.command.indexOf('-l 3000') >= 0, 'frontend должен слушать фиксированный порт 3000: ' + frontend.command);
    assert(frontend.command.indexOf('--no-port-switching') >= 0, 'frontend не должен молча переносить порт: ' + frontend.command);
    const qwen = stacks['learn-harness-app'];
    assert.deepStrictEqual(qwen.readyPorts, [3011], 'Qwen должен остаться на своём порту 3011');
    assert.deepStrictEqual(qwen.tasks[0].ports, [3011]);
}

async function main() {
    const tests = [
        ['Лаунчер: чужой слушатель блокирует запуск до prepare и остаётся жив', testForeignPreflight],
        ['Лаунчер: собственный слушатель становится готовым, остановка освобождает порт', testOwnReadyAndStop],
        ['Лаунчер: после аварийного завершения прошлые процессы стека останавливаются, порт освобождается', testRecoverOwnAfterCrash],
        ['Лаунчер: чужой слушатель после preflight не засчитывается как готовность', testForeignAfterPreflight],
        ['Лаунчер: конфигурация стеков покрывает readyPorts, печать закреплена на 3000', testRealStacksConfig],
    ];
    let failed = 0;
    for (const [name, fn] of tests) {
        const started = Date.now();
        try {
            await fn();
            console.log('PASS  ' + name + '  (' + (Date.now() - started) + ' ms)');
        } catch (error) {
            failed++;
            console.error('FAIL  ' + name + '  (' + (Date.now() - started) + ' ms)');
            console.error(String(error && error.stack ? error.stack : error));
        }
    }
    for (const dir of jobs) {
        try { fs.rmSync(dir, { recursive: true, force: true }); } catch (ignored) { /* временный каталог */ }
    }
    console.log('\nLauncher tests: passed=' + (tests.length - failed) + ' failed=' + failed);
    process.exit(failed ? 1 : 0);
}

main().catch(function (error) {
    console.error(error && error.stack ? error.stack : String(error));
    process.exit(1);
});
