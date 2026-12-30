import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const name = 'dsh-window-pin';

const HELPER_PATH = fileURLToPath(new URL('./helper/DshPin.exe', import.meta.url));

/**
 * The helper needs a real Electron main process to own its button window. Only the
 * Windows desktop host runs the runtime as a child of that process (with IPC); a
 * browser/CLI host has nothing to pin.
 */
function isWindowsDesktopHost() {
  return process.platform === 'win32'
    && typeof process.send === 'function'
    && process.connected === true
    && Number.isInteger(process.ppid)
    && process.ppid > 0;
}

export function apply(ctx) {
  if (!isWindowsDesktopHost()) {
    console.info('[dsh-window-pin] Windows desktop host not detected; the pin button is not started.');
    return;
  }
  if (!existsSync(HELPER_PATH)) {
    console.warn(`[dsh-window-pin] helper executable is missing: ${HELPER_PATH}`);
    return;
  }

  ctx.effect(() => {
    let child = null;
    let stopping = false;
    let restarts = 0;
    let restartTimer = null;

    const start = () => {
      if (stopping) return;
      // Keep a small diagnostic trace on by default so a cold-start problem leaves an attach/render
      // timeline in %TEMP%\dshpin_trace.log; set DSHPIN_TRACE=0 in the environment to turn it off.
      const trace = process.env.DSHPIN_TRACE === '0' ? '0' : '1';
      const proc = spawn(HELPER_PATH, ['--pid', String(process.ppid), '--watch-stdin'], {
        stdio: ['pipe', 'ignore', 'ignore'],
        windowsHide: true,
        env: { ...process.env, DSHPIN_TRACE: trace },
      });
      child = proc;
      proc.stdin?.on('error', () => {});

      proc.on('error', (error) => {
        console.warn(`[dsh-window-pin] failed to start helper: ${error.message}`);
      });

      proc.on('exit', (code, signal) => {
        if (child === proc) child = null;
        if (stopping) return;
        if (restarts >= 10) {
          console.warn(`[dsh-window-pin] helper exited (${code ?? signal}); giving up after ${restarts} restarts.`);
          return;
        }
        restarts += 1;
        restartTimer = setTimeout(start, Math.min(restarts, 5) * 1000);
        restartTimer.unref?.();
      });
    };

    console.info(`[dsh-window-pin] starting helper for desktop window process ${process.ppid}`);
    start();

    return () => {
      stopping = true;
      if (restartTimer) clearTimeout(restartTimer);
      const proc = child;
      child = null;
      if (!proc) return;
      try {
        proc.stdin?.end('exit\n');
      } catch {}
      const killTimer = setTimeout(() => {
        try {
          proc.kill();
        } catch {}
      }, 1500);
      killTimer.unref?.();
    };
  });
}
