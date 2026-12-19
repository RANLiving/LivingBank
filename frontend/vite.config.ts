import { execSync } from 'node:child_process'
import { readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'

// Versão no formato AAAA.MM.DD-n: n = nº de commits de hoje (mín. 1), gerado no momento do build.
function buildVersion(): string {
  const now = new Date()
  const pad = (v: number) => String(v).padStart(2, '0')
  const day = `${now.getFullYear()}.${pad(now.getMonth() + 1)}.${pad(now.getDate())}`
  let n = 1
  try {
    const count = execSync('git rev-list --count --since=midnight HEAD', { encoding: 'utf8' }).trim()
    n = Math.max(1, Number(count) || 1)
  } catch {
    // sem git (ex.: build num pacote) fica -1
  }
  // Piso manual (frontend/build-min.txt): garante que cada APK publicada tem número maior que as anteriores,
  // mesmo sem commits novos. Subir o número nesse ficheiro sempre que se publica uma APK nova.
  try {
    const minFile = resolve(import.meta.dirname, 'build-min.txt')
    const min = Number(readFileSync(minFile, 'utf8').trim()) || 0
    n = Math.max(n, min)
  } catch {
    // sem ficheiro de piso
  }
  return `${day}-${n}`
}

const APP_VERSION = buildVersion()

// Escreve version.json e copia o CHANGELOG para o dist, para o VPS os publicar.
function publishMeta(): Plugin {
  return {
    name: 'livingbank-publish-meta',
    apply: 'build',
    closeBundle() {
      const dist = resolve(import.meta.dirname, 'dist')
      writeFileSync(
        resolve(dist, 'version.json'),
        JSON.stringify({ version: APP_VERSION, builtAt: new Date().toISOString() }, null, 2),
      )
      const changelog = readFileSync(resolve(import.meta.dirname, '..', 'CHANGELOG.md'), 'utf8')
      writeFileSync(resolve(dist, 'CHANGELOG.md'), changelog)
    },
  }
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), publishMeta()],
  define: {
    __APP_VERSION__: JSON.stringify(APP_VERSION),
  },
})
