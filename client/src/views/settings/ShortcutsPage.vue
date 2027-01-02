<script setup lang="ts">
import { onUnmounted, reactive, ref } from 'vue'

const emit = defineEmits<{ (e: 'notify', msg: string): void }>()

interface Binding {
  id: string
  label: string
  desc: string
  keys: string[]
  defaults: string[]
}

const items = reactive<Binding[]>([
  {
    id: 'ascii_mode',
    label: '切换中／英文',
    desc: '按下后切换中文与西文输入状态',
    keys: ['Shift'],
    defaults: ['Shift'],
  },
  {
    id: 'schema_menu',
    label: '方案选单',
    desc: '呼出输入方案菜单',
    keys: ['Ctrl', '`'],
    defaults: ['Ctrl', '`'],
  },
  {
    id: 'prev_page',
    label: '上一页',
    desc: '候选列表向前翻页',
    keys: ['-'],
    defaults: ['-'],
  },
  {
    id: 'next_page',
    label: '下一页',
    desc: '候选列表向后翻页',
    keys: ['='],
    defaults: ['='],
  },
])

const recording = ref<string | null>(null)
const pending = ref<string[]>([])

function normalizeKey(e: KeyboardEvent): string | null {
  const code = e.code
  if (/^Key[A-Z]$/.test(code)) return code.slice(3)
  if (/^Digit[0-9]$/.test(code)) return code.slice(5)
  const map: Record<string, string> = {
    Minus: '-',
    Equal: '=',
    Backquote: '`',
    Comma: ',',
    Period: '.',
    Slash: '/',
    Semicolon: ';',
    Quote: "'",
    BracketLeft: '[',
    BracketRight: ']',
    Backslash: '\\',
    Space: 'Space',
    Enter: 'Enter',
    Tab: 'Tab',
    Backspace: 'Backspace',
    ArrowUp: '↑',
    ArrowDown: '↓',
    ArrowLeft: '←',
    ArrowRight: '→',
  }
  if (map[code]) return map[code]
  if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) return null
  if (e.key.length === 1) return e.key.toUpperCase()
  return null
}

function onKey(e: KeyboardEvent) {
  if (recording.value === null) return
  e.preventDefault()
  e.stopPropagation()

  if (e.key === 'Escape') {
    stopRecord()
    return
  }

  const mods: string[] = []
  if (e.ctrlKey) mods.push('Ctrl')
  if (e.altKey) mods.push('Alt')
  if (e.shiftKey) mods.push('Shift')

  const base = normalizeKey(e)

  // still holding only modifiers – preview what we have so far
  if (base === null) {
    pending.value = mods
    return
  }

  const item = items.find((x) => x.id === recording.value)
  if (item) {
    item.keys = [...mods, base]
    emit('notify', `「${item.label}」已改为 ${item.keys.join(' + ')}`)
  }
  stopRecord()
}

function startRecord(item: Binding) {
  recording.value = item.id
  pending.value = []
  window.addEventListener('keydown', onKey, true)
}

function stopRecord() {
  recording.value = null
  pending.value = []
  window.removeEventListener('keydown', onKey, true)
}

onUnmounted(stopRecord)

function displayKeys(item: Binding) {
  return recording.value === item.id && pending.value.length ? pending.value : item.keys
}

function reset() {
  items.forEach((it) => (it.keys = [...it.defaults]))
  emit('notify', '已恢复默认快捷键')
}

function save() {
  emit('notify', '已保存到 default.custom.yaml，重新部署后生效')
}
</script>

<template>
  <div class="page">
    <header class="head">
      <h1>快捷键</h1>
      <p>点击任意一项，然后直接按下新的按键组合。</p>
    </header>

    <div class="card list">
      <button
        v-for="item in items"
        :key="item.id"
        type="button"
        class="bind"
        :class="{ recording: recording === item.id }"
        :aria-label="`${item.label}，当前 ${item.keys.join(' 加 ')}，点击修改`"
        @click="startRecord(item)"
      >
        <span class="bind-text">
          <span class="bind-label">{{ item.label }}</span>
          <span class="bind-desc">{{ item.desc }}</span>
        </span>

        <span v-if="recording === item.id" class="rec">
          <i class="pulse" />
          {{ pending.length ? '' : '请按下新的快捷键…' }}
          <template v-if="pending.length">
            <span v-for="k in pending" :key="k" class="kbd">{{ k }}</span>
          </template>
        </span>
        <span v-else class="keys">
          <span v-for="(k, i) in displayKeys(item)" :key="k + i" class="kbd">{{ k }}</span>
          <svg class="edit" viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
            <path
              d="M9.9 3.4l2.7 2.7M3.6 12.4l.5-2.8 6-6a1.2 1.2 0 0 1 1.7 0l.6.6a1.2 1.2 0 0 1 0 1.7l-6 6z"
              fill="none"
              stroke="currentColor"
              stroke-width="1.3"
              stroke-linecap="round"
              stroke-linejoin="round"
            />
          </svg>
        </span>
      </button>
    </div>

    <p class="tip">录制时按 Esc 取消；改动写入 default.custom.yaml 的 key_binder/bindings。</p>

    <div class="actions">
      <button type="button" class="btn btn-ghost" @click="reset">恢复默认</button>
      <span class="spacer" />
      <button type="button" class="btn btn-primary" @click="save">保存并部署</button>
    </div>
  </div>
</template>

<style scoped>
.page {
  padding: 38px 52px 44px;
}

.head h1 {
  font-size: 22px;
  font-weight: 650;
  letter-spacing: -0.02em;
}

.head p {
  margin-top: 6px;
  font-size: 13px;
  color: var(--text-2);
}

.list {
  margin-top: 22px;
  overflow: hidden;
}

.bind {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
  width: 100%;
  min-height: 64px;
  padding: 12px 16px;
  border: 0;
  background: transparent;
  text-align: left;
  transition: background-color 0.12s ease;
}

.bind + .bind {
  border-top: 1px solid var(--border);
}

.bind:hover {
  background: var(--bg-subtle);
}

.bind.recording {
  background: var(--bg-subtle);
}

.bind-text {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}

.bind-label {
  font-size: 13.5px;
  font-weight: 550;
}

.bind-desc {
  font-size: 11.5px;
  color: var(--text-3);
}

.keys {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  flex: none;
  color: var(--text-3);
}

.edit {
  margin-left: 6px;
  opacity: 0;
  transition: opacity 0.12s ease;
}

.bind:hover .edit,
.bind:focus-visible .edit {
  opacity: 1;
}

.rec {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  flex: none;
  min-height: 24px;
  font-size: 12px;
  color: var(--text-2);
}

.pulse {
  width: 6px;
  height: 6px;
  margin-right: 4px;
  border-radius: 50%;
  background: var(--accent);
  animation: pulse 1.1s ease-in-out infinite;
}

@keyframes pulse {
  50% {
    opacity: 0.25;
  }
}

.tip {
  margin-top: 12px;
  font-size: 11.5px;
  color: var(--text-3);
}

.actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 26px;
}

.actions .spacer {
  flex: 1;
}
</style>
