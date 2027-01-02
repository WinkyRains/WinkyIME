<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import WMark from '../components/WMark.vue'
import { call, inShell, onHostEvent, postToShell } from '../shell'
import type { HostEvent } from '../shell'

const props = withDefaults(
  defineProps<{
    initialInstalled?: boolean
  }>(),
  { initialInstalled: false },
)

const emit = defineEmits<{ (e: 'open-settings'): void }>()

type Step =
  | 'welcome'
  | 'license'
  | 'location'
  | 'options'
  | 'reinstall'
  | 'progress'
  | 'done'
  | 'uninstall'
  | 'failed'

type InstallMode = 'keep' | 'clean' | 'import'

interface InstallState {
  state: 'not-installed' | 'installed' | 'incomplete' | 'broken'
  programDir: string
  userDir: string
  version: string
  detail: string
  payloadDir: string
  tsfRegistered: boolean
  serverRunning: boolean
  hasCore: boolean
  hasUserData: boolean
  hasBuild: boolean
  customYamlCount: number
  wordDbBytes: number
}

const q = new URLSearchParams(location.search).get('step')
const valid: Step[] = [
  'welcome',
  'license',
  'location',
  'options',
  'reinstall',
  'progress',
  'done',
  'uninstall',
  'failed',
]
const step = ref<Step>(valid.includes(q as Step) ? (q as Step) : 'welcome')

const agreed = ref(false)
const programDir = ref('C:\\Program Files\\WinkyIME')
const userDir = ref('C:\\Users\\Administrator\\AppData\\Roaming\\WinkyIME')
const installFont = ref(true)
const keepData = ref(false)

const loading = ref(true)
const state = ref<InstallState | null>(null)
const errorMessage = ref('')

const reinstallMode = ref<InstallMode>('keep')
const importFrom = ref('')
const cleanDict = ref(false)

const installedState = computed(() => state.value?.state ?? 'not-installed')
const isInstalled = computed(() => installedState.value === 'installed')
const isNew = computed(() => installedState.value === 'not-installed')

/* ---------- install progress ---------- */

const progressPercent = ref(0)
const progressStage = ref('copy')
const progressDetail = ref('')

const stages = [
  { key: 'copy', label: '复制程序文件', detail: '服务、输入法模块、图标与默认配置' },
  { key: 'register', label: '注册输入法', detail: '向系统注册 WinkyIME 输入法' },
  { key: 'config', label: '写入配置', detail: '简体拼音、磨砂主题与图标映射' },
  { key: 'deploy', label: '首次部署', detail: '编译词库，通常需要一两秒' },
]

const stageIndex = computed(() => {
  if (progressStage.value === 'done') return stages.length
  const i = stages.findIndex((s) => s.key === progressStage.value)
  return i < 0 ? 0 : i
})

function stageState(i: number): 'done' | 'active' | 'todo' {
  if (i < stageIndex.value) return 'done'
  if (i === stageIndex.value) return 'active'
  return 'todo'
}

const order: Step[] = ['welcome', 'license', 'location', 'options', 'progress', 'done']
const stepIndex = computed(() => order.indexOf(step.value))

let timer = 0
let unsubscribe: (() => void) | null = null

function mockState(installed: boolean): InstallState {
  return {
    state: installed ? 'installed' : 'not-installed',
    programDir: 'C:\\Program Files\\WinkyIME',
    userDir: 'C:\\Users\\Administrator\\AppData\\Roaming\\WinkyIME',
    version: '0.18.0.0',
    detail: installed ? '已安装，输入法已注册。' : '',
    payloadDir: '',
    tsfRegistered: installed,
    serverRunning: installed,
    hasCore: installed,
    hasUserData: installed,
    hasBuild: installed,
    customYamlCount: installed ? 3 : 0,
    wordDbBytes: installed ? 1280000 : 0,
  }
}

function applyState(st: InstallState) {
  programDir.value = st.programDir || programDir.value
  userDir.value = st.userDir || userDir.value
}

function formatBytes(n: number) {
  if (!n) return '0 B'
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`
  return `${(n / 1024 / 1024).toFixed(1)} MB`
}

function handleHostEvent(ev: HostEvent) {
  if (ev.type !== 'progress') return
  const stage = String(ev.stage ?? '')
  if (stage === 'error') {
    errorMessage.value = String(ev.detail || ev.label || '操作失败')
    return
  }
  progressStage.value = stage
  progressPercent.value = Number(ev.percent ?? 0)
  progressDetail.value = String(ev.detail ?? '')
  if (stage === 'done') progressPercent.value = 100
}

onMounted(async () => {
  unsubscribe = onHostEvent(handleHostEvent)
  if (!inShell) {
    state.value = mockState(props.initialInstalled)
    applyState(state.value)
    loading.value = false
    return
  }
  try {
    const st = await call<InstallState>('probe')
    state.value = st
    applyState(st)
  } catch (e) {
    errorMessage.value = (e as Error).message
  } finally {
    loading.value = false
  }
})

onUnmounted(() => {
  window.clearInterval(timer)
  if (unsubscribe) unsubscribe()
})

/* ---------- navigation ---------- */

function back() {
  const map: Partial<Record<Step, Step>> = {
    license: 'welcome',
    location: 'license',
    options: 'location',
    reinstall: 'welcome',
  }
  const to = map[step.value]
  if (to) step.value = to
}

function next() {
  if (step.value === 'welcome') step.value = 'license'
  else if (step.value === 'license' && agreed.value) step.value = 'location'
  else if (step.value === 'location') step.value = 'options'
  else if (step.value === 'options' || step.value === 'reinstall') startInstall()
}

function goReinstall() {
  reinstallMode.value = 'keep'
  importFrom.value = ''
  cleanDict.value = false
  step.value = 'reinstall'
}

function goUninstall() {
  keepData.value = false
  step.value = 'uninstall'
}

/* ---------- real actions ---------- */

function simulateInstall() {
  window.clearInterval(timer)
  timer = window.setInterval(() => {
    progressPercent.value = Math.min(100, progressPercent.value + 5 + Math.random() * 5)
    const p = progressPercent.value
    progressStage.value =
      p < 34 ? 'copy' : p < 58 ? 'register' : p < 74 ? 'config' : p < 100 ? 'deploy' : 'done'
    if (p >= 100) {
      window.clearInterval(timer)
      window.setTimeout(() => {
        if (step.value === 'progress') step.value = 'done'
      }, 520)
    }
  }, 180)
}

async function startInstall() {
  step.value = 'progress'
  progressPercent.value = 0
  progressStage.value = 'copy'
  progressDetail.value = ''
  errorMessage.value = ''

  if (!inShell) {
    simulateInstall()
    return
  }

  try {
    const st = await call<InstallState>('install', {
      mode: reinstallMode.value,
      programDir: programDir.value,
      userDir: userDir.value,
      importFrom: importFrom.value,
      cleanDict: cleanDict.value,
      installFont: installFont.value,
    })
    state.value = st
    applyState(st)
    step.value = 'done'
  } catch (e) {
    errorMessage.value = (e as Error).message
    step.value = 'failed'
  }
}

async function pickFolder() {
  if (!inShell) return
  try {
    const res = await call<{ path?: string; cancelled?: boolean }>('pick:folder')
    if (res && res.path) importFrom.value = res.path
  } catch {
    /* 取消或失败都保持原值 */
  }
}

const uninstalling = ref(false)

async function doUninstall() {
  if (uninstalling.value) return
  if (!inShell) {
    state.value = mockState(false)
    step.value = 'welcome'
    return
  }
  uninstalling.value = true
  errorMessage.value = ''
  try {
    const st = await call<InstallState>('uninstall', {
      removeData: keepData.value,
      programDir: programDir.value,
      userDir: userDir.value,
    })
    state.value = st
    applyState(st)
    step.value = 'welcome'
  } catch (e) {
    errorMessage.value = (e as Error).message
    step.value = 'failed'
  } finally {
    uninstalling.value = false
  }
}

function openSettings() {
  if (inShell) {
    call('open:settings').catch(() => {})
  } else {
    emit('open-settings')
  }
}

function finish() {
  postToShell('win:close')
}
</script>

<template>
  <section class="win setup" aria-label="WinkyIME 安装引导">
    <header class="win-head">
      <div class="brand">
        <WMark :size="18" />
        <span>WinkyIME</span>
      </div>
      <div v-if="stepIndex >= 0 && step !== 'welcome' && step !== 'done'" class="bars" aria-hidden="true">
        <i v-for="n in 5" :key="n" :class="{ on: n <= stepIndex }" />
      </div>
    </header>

    <main class="win-body">
      <Transition name="page" mode="out-in">
        <!-- ---------------- welcome ---------------- -->
        <div v-if="step === 'welcome'" key="welcome" class="page welcome">
          <template v-if="loading">
            <WMark :size="56" tone="invert" />
            <h1>检查中</h1>
            <p class="lead">正在检查本机的 WinkyIME 安装状态…</p>
          </template>

          <template v-else-if="isNew">
            <WMark :size="56" tone="invert" />
            <h1>安装 WinkyIME</h1>
            <p class="lead">
              开箱即用的简体中文输入法。<br />
              更轻，更安静，默认设置就好用。
            </p>
            <div class="meta">
              <span>开发预览版</span>
              <span class="dot" />
              <span>GPL-3.0</span>
              <span class="dot" />
              <span>简体中文</span>
            </div>
          </template>

          <template v-else-if="isInstalled">
            <WMark :size="56" tone="invert" />
            <h1>WinkyIME 已安装</h1>
            <p class="lead">当前版本 v{{ state?.version }}。你可以重新安装，或先卸载它。</p>
            <div class="info">
              <div class="info-row">
                <span>程序目录</span>
                <code>{{ programDir }}</code>
              </div>
              <div class="info-row">
                <span>用户数据</span>
                <code>{{ userDir }}</code>
              </div>
              <div class="info-row">
                <span>配置与词库</span>
                <code>{{ state?.customYamlCount }} 个配置文件 · {{ formatBytes(state?.wordDbBytes ?? 0) }}</code>
              </div>
            </div>
          </template>

          <template v-else-if="installedState === 'incomplete'">
            <WMark :size="56" tone="invert" />
            <h1>安装不完整</h1>
            <p class="lead">{{ state?.detail }}</p>
            <div class="info">
              <div class="info-row">
                <span>程序目录</span>
                <code>{{ programDir }}</code>
              </div>
              <div class="info-row">
                <span>用户数据</span>
                <code>{{ userDir }}</code>
              </div>
            </div>
          </template>

          <template v-else>
            <WMark :size="56" tone="invert" />
            <h1>安装需要修复</h1>
            <p class="lead">{{ state?.detail }}</p>
            <div class="info">
              <div class="info-row">
                <span>程序目录</span>
                <code>{{ programDir }}</code>
              </div>
            </div>
          </template>
        </div>

        <!-- ---------------- license ---------------- -->
        <div v-else-if="step === 'license'" key="license" class="page">
          <h1>许可协议</h1>
          <p class="lead">WinkyIME 以 GPL-3.0 开源，基于以下开源组件构建。</p>

          <div class="components">
            <div class="comp">
              <div>
                <div class="comp-name">Weasel</div>
                <div class="comp-ver">0.18.0</div>
              </div>
              <span class="tag">GPL-3.0</span>
            </div>
            <div class="comp">
              <div>
                <div class="comp-name">librime</div>
                <div class="comp-ver">1.18.0</div>
              </div>
              <span class="tag">GPL-3.0</span>
            </div>
            <div class="comp">
              <div>
                <div class="comp-name">Mochi Mono</div>
                <div class="comp-ver">候选窗等宽字体</div>
              </div>
              <span class="tag">SIL OFL 1.1</span>
            </div>
          </div>

          <label class="check">
            <input v-model="agreed" type="checkbox" />
            <span class="box" aria-hidden="true" />
            <span class="check-text">
              我已阅读并同意
              <a
                href="https://www.gnu.org/licenses/gpl-3.0.txt"
                target="_blank"
                rel="noreferrer"
              >GPL-3.0 许可协议</a>
            </span>
          </label>
        </div>

        <!-- ---------------- location ---------------- -->
        <div v-else-if="step === 'location'" key="location" class="page">
          <h1>安装位置</h1>
          <p class="lead">选择程序与用户数据的存放位置。</p>

          <div class="field">
            <label for="dir-program">程序目录</label>
            <div class="path">
              <input id="dir-program" v-model="programDir" class="input mono" spellcheck="false" />
            </div>
          </div>

          <div class="field">
            <label for="dir-user">用户数据目录</label>
            <div class="path">
              <input id="dir-user" v-model="userDir" class="input mono" spellcheck="false" />
            </div>
          </div>

          <p class="hint">需要约 50 MB 磁盘空间。用户数据目录用于保存配置、词库与日志。</p>
        </div>

        <!-- ---------------- options ---------------- -->
        <div v-else-if="step === 'options'" key="options" class="page">
          <h1>安装选项</h1>
          <p class="lead">只保留会真正用到的东西。</p>

          <div class="option">
            <div>
              <div class="opt-name">安装 Mochi Mono 字体</div>
              <div class="opt-sub">候选窗使用的等宽字体；不安装时会回退到系统字体。</div>
            </div>
            <button
              type="button"
              class="switch"
              role="switch"
              :aria-checked="installFont"
              aria-label="安装 Mochi Mono 字体"
              @click="installFont = !installFont"
            />
          </div>
        </div>

        <!-- ---------------- reinstall mode ---------------- -->
        <div v-else-if="step === 'reinstall'" key="reinstall" class="page">
          <h1>重新安装</h1>
          <p class="lead">选择如何处理已有的用户数据。</p>

          <div class="modes">
            <button
              type="button"
              class="mode"
              :class="{ active: reinstallMode === 'keep' }"
              :aria-pressed="reinstallMode === 'keep'"
              @click="reinstallMode = 'keep'"
            >
              <span class="mode-name">保留现有配置</span>
              <span class="mode-desc">只覆盖程序文件，配置、词库和自定义保持不变。</span>
            </button>
            <button
              type="button"
              class="mode"
              :class="{ active: reinstallMode === 'clean' }"
              :aria-pressed="reinstallMode === 'clean'"
              @click="reinstallMode = 'clean'"
            >
              <span class="mode-name">清除旧配置</span>
              <span class="mode-desc">先备份旧配置到 zip，再恢复为默认设置。</span>
            </button>
            <button
              type="button"
              class="mode"
              :class="{ active: reinstallMode === 'import' }"
              :aria-pressed="reinstallMode === 'import'"
              @click="reinstallMode = 'import'"
            >
              <span class="mode-name">导入已有配置</span>
              <span class="mode-desc">从其他目录复制 *.yaml 与图标，不导入编译缓存。</span>
            </button>
          </div>

          <template v-if="reinstallMode === 'clean'">
            <label class="check">
              <input v-model="cleanDict" type="checkbox" />
              <span class="box" aria-hidden="true" />
              <span class="check-text">同时清除个人词库（不可恢复，备份 zip 中保留）</span>
            </label>
            <p class="hint">旧配置会先打包到 WinkyIME 备份目录，文件名带时间戳。</p>
          </template>

          <template v-if="reinstallMode === 'import'">
            <div class="field">
              <label for="import-from">配置目录</label>
              <div class="path">
                <input
                  id="import-from"
                  v-model="importFrom"
                  class="input mono"
                  spellcheck="false"
                  placeholder="选择包含 *.custom.yaml 的目录"
                />
                <button type="button" class="btn btn-secondary" @click="pickFolder">浏览</button>
              </div>
            </div>
            <p class="hint">丢失的默认配置会自动补齐；build 目录与安装信息不会导入。</p>
          </template>
        </div>

        <!-- ---------------- progress ---------------- -->
        <div v-else-if="step === 'progress'" key="progress" class="page">
          <h1>正在安装</h1>
          <p class="lead">请稍候，正在完成 WinkyIME 的安装。</p>

          <div class="stages">
            <div v-for="(s, i) in stages" :key="s.key" class="stage">
              <span class="s-icon" :class="stageState(i)">
                <svg v-if="stageState(i) === 'done'" viewBox="0 0 16 16" width="12" height="12">
                  <polyline
                    points="3.5,8.5 6.5,11.5 12.5,4.5"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="1.8"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  />
                </svg>
                <i v-else-if="stageState(i) === 'active'" class="spinner" />
              </span>
              <div class="s-text">
                <div class="s-label">{{ s.label }}</div>
                <div class="s-detail">
                  {{ i === stageIndex && progressDetail ? progressDetail : s.detail }}
                </div>
              </div>
            </div>
          </div>

          <div class="bar">
            <div class="bar-fill" :style="{ width: progressPercent + '%' }" />
          </div>
        </div>

        <!-- ---------------- done ---------------- -->
        <div v-else-if="step === 'done'" key="done" class="page center">
          <span class="done-badge">
            <svg viewBox="0 0 24 24" width="22" height="22">
              <polyline
                points="5,12.5 10,17.5 19,7"
                fill="none"
                stroke="currentColor"
                stroke-width="2.2"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
          </span>
          <h1>安装完成</h1>
          <p class="lead">
            WinkyIME 已就绪。在 Windows 设置 → 时间和语言 → 语言和区域 中添加它，<br />
            或直接按 <span class="kbd">Ctrl</span> + <span class="kbd">Space</span> 切换。
          </p>
          <div class="info compact">
            <div class="info-row">
              <span>安装到</span>
              <code>{{ programDir }}</code>
            </div>
          </div>
        </div>

        <!-- ---------------- failed ---------------- -->
        <div v-else-if="step === 'failed'" key="failed" class="page">
          <h1>操作未完成</h1>
          <p class="lead">{{ errorMessage || '出现了未知错误。' }}</p>
          <p class="hint">常见原因：没有管理员权限、目标文件被占用，或安装文件不完整。</p>
        </div>

        <!-- ---------------- uninstall ---------------- -->
        <div v-else-if="step === 'uninstall'" key="uninstall" class="page">
          <h1>卸载 WinkyIME</h1>
          <p class="lead">将从本机移除 WinkyIME 输入法及其程序文件。</p>

          <div class="info">
            <div class="info-row">
              <span>程序目录</span>
              <code>{{ programDir }}</code>
            </div>
            <div class="info-row">
              <span>用户数据</span>
              <code>{{ userDir }}</code>
            </div>
          </div>

          <label class="check">
            <input v-model="keepData" type="checkbox" />
            <span class="box" aria-hidden="true" />
            <span class="check-text">同时删除用户数据（配置、词库与日志）</span>
          </label>

          <p class="hint">卸载后需要重新安装才能恢复使用；保留的用户数据会在下次安装时继续生效。</p>
        </div>
      </Transition>
    </main>

    <footer class="win-foot">
      <!-- welcome -->
      <template v-if="step === 'welcome'">
        <template v-if="loading">
          <span class="foot-spacer" />
          <button type="button" class="btn btn-primary" disabled>检查中…</button>
        </template>
        <template v-else-if="isNew">
          <span class="foot-spacer" />
          <button type="button" class="btn btn-primary" @click="next">开始安装</button>
        </template>
        <template v-else-if="isInstalled">
          <button type="button" class="btn btn-danger" @click="goUninstall">卸载</button>
          <span class="foot-spacer" />
          <button type="button" class="btn btn-secondary" @click="goReinstall">重新安装</button>
        </template>
        <template v-else>
          <button type="button" class="btn btn-danger" @click="goUninstall">卸载</button>
          <span class="foot-spacer" />
          <button type="button" class="btn btn-primary" @click="goReinstall">重新安装</button>
        </template>
      </template>

      <template v-else-if="step === 'license'">
        <button type="button" class="btn btn-ghost" @click="back">上一步</button>
        <span class="foot-spacer" />
        <button type="button" class="btn btn-primary" :disabled="!agreed" @click="next">继续</button>
      </template>

      <template v-else-if="step === 'location' || step === 'options'">
        <button type="button" class="btn btn-ghost" @click="back">上一步</button>
        <span class="foot-spacer" />
        <button type="button" class="btn btn-primary" @click="next">
          {{ step === 'options' ? '安装' : '继续' }}
        </button>
      </template>

      <template v-else-if="step === 'reinstall'">
        <button type="button" class="btn btn-ghost" @click="back">上一步</button>
        <span class="foot-spacer" />
        <button
          type="button"
          class="btn btn-primary"
          :disabled="reinstallMode === 'import' && !importFrom"
          @click="next"
        >
          开始重装
        </button>
      </template>

      <template v-else-if="step === 'progress'">
        <span class="foot-spacer" />
        <button type="button" class="btn btn-primary" disabled>请稍候…</button>
      </template>

      <template v-else-if="step === 'done'">
        <span class="foot-spacer" />
        <button type="button" class="btn btn-secondary" @click="openSettings">打开设置中心</button>
        <button type="button" class="btn btn-primary" @click="finish">完成</button>
      </template>

      <template v-else-if="step === 'failed'">
        <span class="foot-spacer" />
        <button type="button" class="btn btn-primary" @click="step = 'welcome'">返回</button>
      </template>

      <template v-else-if="step === 'uninstall'">
        <button type="button" class="btn btn-ghost" @click="step = 'welcome'">取消</button>
        <span class="foot-spacer" />
        <button type="button" class="btn btn-danger-solid" :disabled="uninstalling" @click="doUninstall">
          {{ uninstalling ? '正在卸载…' : '卸载' }}
        </button>
      </template>
    </footer>
  </section>
</template>

<style scoped>
.win {
  display: flex;
  flex-direction: column;
  width: 720px;
  height: 480px;
  border-radius: 14px;
  background: var(--bg);
  box-shadow: 0 1px 0 rgba(255, 255, 255, 0.6) inset, 0 24px 60px -24px rgba(0, 0, 0, 0.32),
    0 2px 6px rgba(0, 0, 0, 0.06);
  overflow: hidden;
}

.win-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  height: 56px;
  padding: 0 28px;
  flex: none;
}

.brand {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  font-weight: 600;
  letter-spacing: 0.01em;
}

.bars {
  display: flex;
  gap: 4px;
}

.bars i {
  width: 16px;
  height: 3px;
  border-radius: 999px;
  background: #e4e4e8;
  transition: background-color 0.2s ease;
}

.bars i.on {
  background: #111111;
}

.win-body {
  flex: 1;
  min-height: 0;
  padding: 0 56px 0;
  overflow-y: auto;
}

.page {
  display: flex;
  flex-direction: column;
  height: 100%;
  padding: 12px 0 24px;
}

.page h1 {
  font-size: 24px;
  font-weight: 650;
  letter-spacing: -0.02em;
  line-height: 1.25;
}

.lead {
  margin-top: 10px;
  color: var(--text-2);
  font-size: 13.5px;
  line-height: 1.7;
}

/* welcome */
.welcome {
  padding-top: 26px;
}

.welcome h1 {
  margin-top: 22px;
}

.meta {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-top: auto;
  padding-top: 20px;
  color: var(--text-3);
  font-size: 12px;
}

.meta .dot {
  width: 2px;
  height: 2px;
  border-radius: 50%;
  background: #c9c9cf;
}

/* info block */
.info {
  margin-top: 22px;
  border: 1px solid var(--border);
  border-radius: 12px;
  padding: 4px 14px;
  background: var(--bg-subtle);
}

.info-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 9px 0;
  font-size: 12px;
  color: var(--text-2);
}

.info-row + .info-row {
  border-top: 1px solid var(--border);
}

.info-row code {
  font-family: var(--font-mono);
  font-size: 11.5px;
  color: var(--text);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.info.compact {
  margin-top: 20px;
}

/* license */
.components {
  margin-top: 22px;
  border: 1px solid var(--border);
  border-radius: 12px;
  padding: 0 14px;
}

.comp {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 10px 0;
}

.comp + .comp {
  border-top: 1px solid var(--border);
}

.comp-name {
  font-size: 13px;
  font-weight: 500;
}

.comp-ver {
  margin-top: 1px;
  font-size: 11.5px;
  color: var(--text-3);
}

.tag {
  font-size: 11px;
  color: var(--text-2);
  padding: 2px 8px;
  border-radius: 999px;
  background: var(--bg-subtle);
  border: 1px solid var(--border);
}

.check {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-top: 18px;
  font-size: 13px;
  cursor: pointer;
  user-select: none;
  width: fit-content;
}

.check input {
  position: absolute;
  opacity: 0;
  width: 0;
  height: 0;
}

.box {
  width: 16px;
  height: 16px;
  flex: none;
  border: 1.5px solid #b9b9c0;
  border-radius: 5px;
  background: #ffffff;
  position: relative;
  transition: background-color 0.12s ease, border-color 0.12s ease;
}

.check input:checked + .box {
  background: #111111;
  border-color: #111111;
}

.check input:checked + .box::after {
  content: "";
  position: absolute;
  left: 4.5px;
  top: 1.5px;
  width: 4px;
  height: 8px;
  border: solid #ffffff;
  border-width: 0 1.6px 1.6px 0;
  transform: rotate(40deg);
}

.check input:focus-visible + .box {
  outline: 2px solid var(--accent);
  outline-offset: 2px;
}

.check-text {
  color: var(--text);
}

.check-text a {
  color: var(--accent);
  text-decoration: none;
}

.check-text a:hover {
  text-decoration: underline;
}

/* location */
.field {
  margin-top: 22px;
}

.field + .field {
  margin-top: 16px;
}

.field label {
  display: block;
  margin-bottom: 7px;
  font-size: 12.5px;
  font-weight: 500;
  color: var(--text);
}

.path {
  display: flex;
  gap: 8px;
}

.path .input {
  flex: 1;
}

.path .btn {
  flex: none;
  height: 34px;
}

.hint {
  margin-top: 16px;
  font-size: 12px;
  color: var(--text-3);
  line-height: 1.6;
}

/* options */
.option {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 24px;
  margin-top: 26px;
  padding: 16px 18px;
  border: 1px solid var(--border);
  border-radius: 12px;
}

.opt-name {
  font-size: 13.5px;
  font-weight: 550;
}

.opt-sub {
  margin-top: 3px;
  font-size: 12px;
  color: var(--text-2);
}

/* reinstall modes */
.modes {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-top: 20px;
}

.mode {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 3px;
  width: 100%;
  padding: 12px 16px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: #ffffff;
  text-align: left;
  transition: border-color 0.12s ease, box-shadow 0.12s ease;
}

.mode:hover {
  border-color: #c9c9cf;
}

.mode.active {
  border-color: #111111;
  box-shadow: 0 0 0 1px #111111;
}

.mode-name {
  font-size: 13.5px;
  font-weight: 550;
}

.mode-desc {
  font-size: 12px;
  color: var(--text-2);
  line-height: 1.5;
}

/* progress */
.stages {
  margin-top: 20px;
  border: 1px solid var(--border);
  border-radius: 12px;
  padding: 6px 16px;
}

.stage {
  display: flex;
  gap: 12px;
  padding: 10px 0;
  align-items: flex-start;
}

.stage + .stage {
  border-top: 1px solid var(--border);
}

.s-icon {
  width: 20px;
  height: 20px;
  margin-top: 1px;
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  border-radius: 50%;
  color: #ffffff;
  background: #e6e6ea;
  transition: background-color 0.2s ease;
}

.s-icon.done {
  background: #111111;
}

.s-icon.active {
  background: transparent;
  border: 1.5px solid #d5d5da;
}

.spinner {
  width: 12px;
  height: 12px;
  border-radius: 50%;
  border: 1.6px solid #111111;
  border-right-color: transparent;
  animation: spin 0.75s linear infinite;
  display: block;
}

@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}

.s-label {
  font-size: 13px;
  font-weight: 500;
}

.stage:has(.s-icon.todo) .s-label {
  color: var(--text-3);
  font-weight: 400;
}

.s-detail {
  margin-top: 1px;
  font-size: 11.5px;
  color: var(--text-3);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  max-width: 460px;
}

.bar {
  margin-top: 18px;
  height: 4px;
  border-radius: 999px;
  background: #ececef;
  overflow: hidden;
}

.bar-fill {
  height: 100%;
  background: #111111;
  border-radius: inherit;
  transition: width 0.18s linear;
}

/* done */
.page.center {
  align-items: center;
  text-align: center;
  padding-top: 30px;
  justify-content: center;
  padding-bottom: 0;
}

.done-badge {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 52px;
  height: 52px;
  border-radius: 50%;
  background: #111111;
  color: #ffffff;
  margin-bottom: 20px;
}

.page.center h1 {
  font-size: 22px;
}

.page.center .lead .kbd {
  margin: 0 1px;
  vertical-align: 1px;
}

/* footer */
.win-foot {
  display: flex;
  align-items: center;
  gap: 8px;
  height: 68px;
  padding: 0 28px;
  flex: none;
  border-top: 1px solid var(--border);
  background: var(--bg);
}

.foot-spacer {
  flex: 1;
}

/* page transition */
.page-enter-active,
.page-leave-active {
  transition: opacity 0.16s ease, transform 0.16s ease;
}

.page-enter-from {
  opacity: 0;
  transform: translateY(4px);
}

.page-leave-to {
  opacity: 0;
  transform: translateY(-2px);
}
</style>
