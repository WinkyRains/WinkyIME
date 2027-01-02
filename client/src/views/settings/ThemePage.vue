<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, reactive, ref, watch } from 'vue'
import Segmented from '../../components/Segmented.vue'
import { call, inShell, onHostEvent } from '../../shell'
import type { HostEvent } from '../../shell'

const emit = defineEmits<{ (e: 'notify', msg: string): void }>()

type SchemeId = 'frost' | 'white' | 'ink'

interface Scheme {
  id: SchemeId
  name: string
  desc: string
  yaml: string
  back: string
  alpha: number
  text: string
  textActive: string
  label: string
  labelActive: string
  hilite: string
  hiliteLabel: string
  hiliteAlpha: number
  border: string
  borderHex: string
  borderAlpha: number
}

const schemes: Scheme[] = [
  {
    id: 'frost',
    name: '磨砂',
    desc: '半透明浅灰底，跟随桌面',
    yaml: 'mac_vibrancy',
    back: '#F5F5F7',
    alpha: 85,
    text: '#5C7B85',
    textActive: '#44616B',
    label: '#82A0A8',
    labelActive: '#E5E5EA',
    hilite: '#007AFF',
    hiliteLabel: '#FFFFFF',
    hiliteAlpha: 0.9,
    border: 'rgba(209, 209, 214, 0.55)',
    borderHex: '#D1D1D6',
    borderAlpha: 0.5,
  },
  {
    id: 'white',
    name: '纯白',
    desc: '纯白底，细边框',
    yaml: 'winky_white',
    back: '#FFFFFF',
    alpha: 100,
    text: '#5C5C60',
    textActive: '#111111',
    label: '#9C9CA4',
    labelActive: '#FFFFFF',
    hilite: '#111111',
    hiliteLabel: '#FFFFFF',
    hiliteAlpha: 1,
    border: '#E4E4E8',
    borderHex: '#E4E4E8',
    borderAlpha: 1,
  },
  {
    id: 'ink',
    name: '墨黑',
    desc: '深色底，高对比',
    yaml: 'winky_ink',
    back: '#1C1C1E',
    alpha: 96,
    text: '#A8A8B0',
    textActive: '#FFFFFF',
    label: '#6E6E76',
    labelActive: '#FFFFFF',
    hilite: '#007AFF',
    hiliteLabel: '#FFFFFF',
    hiliteAlpha: 1,
    border: '#2E2E33',
    borderHex: '#2E2E33',
    borderAlpha: 1,
  },
]

const defaults = {
  scheme: 'frost' as SchemeId,
  horizontal: true,
  fontFace: 'Mochi Mono Ligature:Bold, Microsoft YaHei UI',
  fontPoint: 14,
  radius: 12,
  shadow: 12,
  opacity: 85,
  inlinePreedit: false,
}

const s = reactive({ ...defaults })
const current = computed(() => schemes.find((x) => x.id === s.scheme) ?? schemes[0])

function pickScheme(item: Scheme) {
  s.scheme = item.id
  s.opacity = item.alpha
}

const candidates = ['你好', '拟好', '你', '尼', '泥']

function hexToRgba(hex: string, alpha: number) {
  const h = hex.replace('#', '')
  const r = parseInt(h.slice(0, 2), 16)
  const g = parseInt(h.slice(2, 4), 16)
  const b = parseInt(h.slice(4, 6), 16)
  return `rgba(${r}, ${g}, ${b}, ${alpha})`
}

function pct(v: number, min: number, max: number) {
  return ((v - min) / (max - min)) * 100 + '%'
}

/* ---------- live preview ---------- */

const candStyle = computed(() => {
  const c = current.value
  return {
    background: hexToRgba(c.back, s.opacity / 100),
    borderColor: c.border,
    borderRadius: s.radius + 'px',
    boxShadow:
      s.shadow > 0 ? `0 4px ${s.shadow}px rgba(0, 0, 0, ${c.id === 'ink' ? 0.45 : 0.16})` : 'none',
    fontFamily: s.fontFace,
    fontSize: s.fontPoint + 'pt',
  }
})

const candsStyle = computed(() => ({
  flexDirection: s.horizontal ? ('row' as const) : ('column' as const),
  gap: s.horizontal ? '2px' : '2px',
}))

/* ---------- yaml generation ---------- */

function argb(hex: string, alpha: number): string {
  const h = hex.replace('#', '').toUpperCase()
  const a = Math.round(Math.max(0, Math.min(1, alpha)) * 255)
  return '0x' + a.toString(16).padStart(2, '0').toUpperCase() + h
}

function schemeBlock(sc: Scheme, alphaPercent: number): string[] {
  const out: string[] = []
  out.push(`  "preset_color_schemes/${sc.yaml}":`)
  out.push(`    name: "${sc.name}"`)
  out.push('    author: "WinkyIME"')
  out.push('    color_format: argb')
  out.push(`    text_color: ${argb(sc.textActive, 1)}`)
  out.push(`    back_color: ${argb(sc.back, alphaPercent / 100)}`)
  out.push(`    candidate_back_color: 0x00${sc.back.replace('#', '').toUpperCase()}`)
  out.push(`    border_color: ${argb(sc.borderHex, sc.borderAlpha)}`)
  out.push('    shadow_color: 0x40000000')
  out.push(`    hilited_text_color: ${argb(sc.textActive, 1)}`)
  out.push('    hilited_back_color: 0x00000000')
  out.push('    hilited_shadow_color: 0x00000000')
  out.push(`    candidate_text_color: ${argb(sc.text, 1)}`)
  out.push('    candidate_shadow_color: 0x00000000')
  out.push(`    label_color: ${argb(sc.label, 1)}`)
  out.push(`    hilited_candidate_text_color: ${argb(sc.hiliteLabel, 1)}`)
  out.push(`    hilited_candidate_back_color: ${argb(sc.hilite, sc.hiliteAlpha)}`)
  out.push('    hilited_candidate_shadow_color: 0x00000000')
  out.push('    hilited_candidate_border_color: 0x00000000')
  out.push(`    hilited_label_color: ${argb(sc.labelActive, 1)}`)
  return out
}

function buildYaml(): string {
  const cur = current.value
  const ui = {
    scheme: s.scheme,
    horizontal: s.horizontal,
    fontFace: s.fontFace,
    fontPoint: s.fontPoint,
    radius: s.radius,
    shadow: s.shadow,
    opacity: s.opacity,
    inlinePreedit: s.inlinePreedit,
  }
  const lines: string[] = []
  lines.push('# WinkyIME candidate window - generated by the settings app')
  lines.push('# winky-ui: ' + JSON.stringify(ui))
  lines.push('patch:')
  // The tray icon is hosted by WinkyIME.exe --tray; keep the engine's legacy
  // tray menu off.
  lines.push('  "style/display_tray_icon": false')
  lines.push('  "show_notifications": [ascii_mode, full_shape]')
  for (const sc of schemes) {
    const alpha = sc.id === s.scheme ? s.opacity : sc.alpha
    lines.push(...schemeBlock(sc, alpha))
  }
  lines.push('')
  lines.push(`  "style/color_scheme": ${cur.yaml}`)
  lines.push(`  "style/color_scheme_dark": ${cur.yaml}`)
  lines.push(`  "style/horizontal": ${s.horizontal}`)
  lines.push(`  "style/inline_preedit": ${s.inlinePreedit}`)
  lines.push('  "style/preedit_type": composition')
  lines.push('  "style/label_format": "%s"')
  lines.push(`  "style/font_face": "${s.fontFace}"`)
  lines.push(`  "style/font_point": ${s.fontPoint}`)
  lines.push(`  "style/label_font_face": "${s.fontFace}"`)
  lines.push(`  "style/label_font_point": ${Math.max(8, s.fontPoint - 1)}`)
  lines.push(`  "style/comment_font_face": "${s.fontFace}"`)
  lines.push(`  "style/comment_font_point": ${Math.max(8, s.fontPoint - 1)}`)
  lines.push('  "style/antialias_mode": cleartype')
  lines.push('  "style/layout/align_type": center')
  lines.push('  "style/layout/border_width": 1')
  lines.push('  "style/layout/margin_x": 16')
  lines.push('  "style/layout/margin_y": 12')
  lines.push('  "style/layout/spacing": 12')
  lines.push('  "style/layout/candidate_spacing": 14')
  lines.push('  "style/layout/hilite_spacing": 8')
  lines.push('  "style/layout/hilite_padding_x": 8')
  lines.push('  "style/layout/hilite_padding_y": 4')
  lines.push('  "style/layout/min_width": 180')
  lines.push(`  "style/layout/corner_radius": ${s.radius}`)
  lines.push(`  "style/layout/round_corner": ${Math.min(8, s.radius)}`)
  lines.push(`  "style/layout/shadow_radius": ${s.shadow}`)
  lines.push('  "style/layout/shadow_offset_x": 0')
  lines.push(`  "style/layout/shadow_offset_y": ${s.shadow > 0 ? 4 : 0}`)
  lines.push('')
  return lines.join('\n')
}

function hydrate(text: string) {
  const m = text.match(/^#\s*winky-ui:\s*(\{.*\})\s*$/m)
  if (!m) return
  try {
    const ui = JSON.parse(m[1]) as Partial<typeof defaults>
    if (ui.scheme && schemes.some((x) => x.id === ui.scheme)) s.scheme = ui.scheme
    if (typeof ui.horizontal === 'boolean') s.horizontal = ui.horizontal
    if (typeof ui.fontFace === 'string' && ui.fontFace) s.fontFace = ui.fontFace
    if (typeof ui.fontPoint === 'number') s.fontPoint = ui.fontPoint
    if (typeof ui.radius === 'number') s.radius = ui.radius
    if (typeof ui.shadow === 'number') s.shadow = ui.shadow
    if (typeof ui.opacity === 'number') s.opacity = ui.opacity
    if (typeof ui.inlinePreedit === 'boolean') s.inlinePreedit = ui.inlinePreedit
  } catch {
    /* 配置里的元数据损坏时保持默认值 */
  }
}

/* ---------- auto apply ---------- */

const status = ref<'idle' | 'saving' | 'applied' | 'error'>('idle')
const statusText = ref('')
const hint = computed(() => {
  if (!inShell) return '原型预览 · 不写入配置'
  if (status.value === 'saving') return '正在应用…'
  if (status.value === 'applied') return statusText.value || '已生效'
  if (status.value === 'error') return statusText.value || '应用失败'
  return '改动会自动写入 weasel.custom.yaml 并立即生效'
})

let hydrating = true
let saveTimer = 0
let lastYaml = ''
let unsubscribe: (() => void) | null = null

async function apply() {
  const yaml = buildYaml()
  if (yaml === lastYaml) return
  lastYaml = yaml
  status.value = 'saving'
  statusText.value = '正在写入 weasel.custom.yaml'
  try {
    await call('config:save', { name: 'weasel.custom.yaml', content: yaml })
  } catch (e) {
    lastYaml = ''
    status.value = 'error'
    statusText.value = (e as Error).message
    emit('notify', '保存失败：' + (e as Error).message)
  }
}

function scheduleSave() {
  if (!inShell || hydrating) return
  window.clearTimeout(saveTimer)
  saveTimer = window.setTimeout(apply, 450)
}

function onHost(ev: HostEvent) {
  if (ev.type !== 'deploy') return
  if (ev.ok) {
    status.value = 'applied'
    statusText.value = `已生效 · ${(Number(ev.ms ?? 0) / 1000).toFixed(1)}s`
  } else {
    status.value = 'error'
    statusText.value = '部署失败：' + String(ev.message || '')
    emit('notify', '部署失败')
  }
}

onMounted(async () => {
  unsubscribe = onHostEvent(onHost)
  if (inShell) {
    try {
      const res = await call<{ exists: boolean; content: string }>('config:read', {
        name: 'weasel.custom.yaml',
      })
      if (res && res.exists) hydrate(res.content)
    } catch {
      /* 读取失败时保留默认值 */
    }
  }
  await nextTick()
  lastYaml = buildYaml()
  hydrating = false
})

onUnmounted(() => {
  window.clearTimeout(saveTimer)
  if (unsubscribe) unsubscribe()
})

watch(s, () => scheduleSave(), { deep: true })

function reset() {
  Object.assign(s, defaults)
  emit('notify', '已恢复默认外观')
}
</script>

<template>
  <div class="page">
    <header class="head">
      <h1>主题</h1>
      <p>调整候选窗的外观，改动即时反映在预览中。</p>
    </header>

    <!-- live preview -->
    <div class="stage">
      <div v-if="s.inlinePreedit" class="inline-preedit">
        ni'hao<i class="caret" />
      </div>

      <div class="cand" :style="candStyle" aria-label="候选窗预览">
        <div v-if="!s.inlinePreedit" class="preedit" :style="{ color: current.textActive }">
          ni'hao
        </div>
        <div class="cands" :style="candsStyle">
          <div
            v-for="(word, i) in candidates"
            :key="word + i"
            class="cand-item"
            :style="
              i === 0
                ? { background: current.hilite, color: current.hiliteLabel }
                : { color: current.text }
            "
          >
            <span class="lab" :style="{ color: i === 0 ? current.hiliteLabel : current.label }">
              {{ i + 1 }}
            </span>
            <span class="word">{{ word }}</span>
          </div>
        </div>
      </div>
    </div>

    <!-- scheme -->
    <h2 class="sec">配色方案</h2>
    <div class="schemes">
      <button
        v-for="item in schemes"
        :key="item.id"
        type="button"
        class="scheme"
        :class="{ active: s.scheme === item.id }"
        :aria-pressed="s.scheme === item.id"
        @click="pickScheme(item)"
      >
        <span class="swatch" :style="{ background: hexToRgba(item.back, 1) }">
          <i class="sw" :style="{ background: item.hilite }" />
          <i class="sw ghost" :style="{ background: item.text }" />
          <i class="sw ghost" :style="{ background: item.text }" />
        </span>
        <span class="scheme-name">
          {{ item.name }}
          <svg v-if="s.scheme === item.id" viewBox="0 0 16 16" width="13" height="13" aria-hidden="true">
            <polyline
              points="3.2,8.4 6.6,11.8 12.8,4.6"
              fill="none"
              stroke="currentColor"
              stroke-width="1.8"
              stroke-linecap="round"
              stroke-linejoin="round"
            />
          </svg>
        </span>
        <span class="scheme-desc">{{ item.desc }}</span>
      </button>
    </div>

    <!-- candidate window -->
    <h2 class="sec">候选窗</h2>
    <div class="card rows">
      <div class="row">
        <div class="row-text">
          <div class="row-title">排列方式</div>
          <div class="row-sub">候选词的排列方向</div>
        </div>
        <Segmented
          v-model="s.horizontal"
          :options="[
            { value: true, label: '横排' },
            { value: false, label: '竖排' },
          ]"
          aria-label="候选词排列方式"
        />
      </div>

      <div class="row">
        <div class="row-text">
          <div class="row-title">字号</div>
          <div class="row-sub">候选词字体大小</div>
        </div>
        <div class="ctrl">
          <input
            v-model.number="s.fontPoint"
            class="range"
            type="range"
            min="12"
            max="22"
            step="1"
            aria-label="字号"
            :style="{ '--fill': pct(s.fontPoint, 12, 22) }"
          />
          <span class="val">{{ s.fontPoint }} pt</span>
        </div>
      </div>

      <div class="row">
        <div class="row-text">
          <div class="row-title">圆角</div>
          <div class="row-sub">候选窗四角的圆润程度</div>
        </div>
        <div class="ctrl">
          <input
            v-model.number="s.radius"
            class="range"
            type="range"
            min="0"
            max="20"
            step="1"
            aria-label="圆角"
            :style="{ '--fill': pct(s.radius, 0, 20) }"
          />
          <span class="val">{{ s.radius }} px</span>
        </div>
      </div>

      <div class="row">
        <div class="row-text">
          <div class="row-title">阴影</div>
          <div class="row-sub">窗口与桌面的层次感</div>
        </div>
        <div class="ctrl">
          <input
            v-model.number="s.shadow"
            class="range"
            type="range"
            min="0"
            max="24"
            step="1"
            aria-label="阴影"
            :style="{ '--fill': pct(s.shadow, 0, 24) }"
          />
          <span class="val">{{ s.shadow }} px</span>
        </div>
      </div>

      <div class="row">
        <div class="row-text">
          <div class="row-title">背景不透明度</div>
          <div class="row-sub">磨砂效果的通透程度</div>
        </div>
        <div class="ctrl">
          <input
            v-model.number="s.opacity"
            class="range"
            type="range"
            min="50"
            max="100"
            step="1"
            aria-label="背景不透明度"
            :style="{ '--fill': pct(s.opacity, 50, 100) }"
          />
          <span class="val">{{ s.opacity }}%</span>
        </div>
      </div>

      <div class="row">
        <div class="row-text">
          <div class="row-title">行内编码</div>
          <div class="row-sub">拼音直接显示在输入位置，而不是候选窗内</div>
        </div>
        <button
          type="button"
          class="switch"
          role="switch"
          :aria-checked="s.inlinePreedit"
          aria-label="行内编码"
          @click="s.inlinePreedit = !s.inlinePreedit"
        />
      </div>
    </div>

    <!-- font -->
    <h2 class="sec">字体</h2>
    <div class="card rows">
      <div class="row">
        <div class="row-text">
          <div class="row-title">候选字体</div>
          <div class="row-sub">按顺序回退，逗号分隔</div>
        </div>
        <input
          v-model="s.fontFace"
          class="input mono font-input"
          spellcheck="false"
          aria-label="候选字体"
        />
      </div>
    </div>

    <div class="actions">
      <button type="button" class="btn btn-ghost" @click="reset">恢复默认</button>
      <span class="spacer" />
      <span class="save-hint" :class="status">{{ hint }}</span>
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

/* ---------- preview ---------- */

.stage {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
  height: 236px;
  margin-top: 22px;
  border-radius: 14px;
  background: radial-gradient(#dedee3 1px, transparent 1px) 0 0 / 18px 18px, #f4f4f6;
  overflow: hidden;
}

.inline-preedit {
  font-family: var(--font-mono);
  font-size: 20px;
  color: #44616b;
  letter-spacing: 0.01em;
}

.caret {
  display: inline-block;
  width: 1.5px;
  height: 1.1em;
  margin-left: 2px;
  vertical-align: -0.16em;
  background: #111111;
  animation: blink 1.05s steps(1) infinite;
}

@keyframes blink {
  50% {
    opacity: 0;
  }
}

.cand {
  display: inline-flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
  padding: 9px 10px 10px;
  border: 1px solid transparent;
  transition: border-radius 0.14s ease, box-shadow 0.14s ease, background-color 0.14s ease;
}

.preedit {
  padding: 0 6px;
  font-size: 0.9em;
  opacity: 0.85;
  letter-spacing: 0.02em;
}

.cands {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
}

.cand-item {
  display: inline-flex;
  align-items: baseline;
  gap: 5px;
  padding: 3px 9px;
  border-radius: 8px;
  line-height: 1.45;
  white-space: nowrap;
}

.lab {
  font-size: 0.78em;
  font-family: var(--font-mono);
  opacity: 0.95;
}

/* ---------- sections ---------- */

.sec {
  margin: 28px 0 10px;
  font-size: 12px;
  font-weight: 600;
  color: var(--text-2);
  letter-spacing: 0.04em;
}

.schemes {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 10px;
}

.scheme {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: #ffffff;
  text-align: left;
  transition: border-color 0.12s ease, box-shadow 0.12s ease;
}

.scheme:hover {
  border-color: #c9c9cf;
}

.scheme.active {
  border-color: #111111;
  box-shadow: 0 0 0 1px #111111;
}

.swatch {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 5px;
  width: 100%;
  height: 46px;
  border-radius: 8px;
  border: 1px solid rgba(0, 0, 0, 0.07);
}

.sw {
  width: 14px;
  height: 6px;
  border-radius: 3px;
}

.sw:first-child {
  width: 22px;
  height: 14px;
  border-radius: 5px;
}

.sw.ghost {
  opacity: 0.45;
}

.scheme-name {
  display: flex;
  align-items: center;
  justify-content: space-between;
  width: 100%;
  margin-top: 9px;
  font-size: 13px;
  font-weight: 600;
}

.scheme-desc {
  margin-top: 1px;
  font-size: 11.5px;
  color: var(--text-3);
  line-height: 1.4;
}

/* ---------- rows ---------- */

.rows {
  overflow: hidden;
}

.row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 24px;
  min-height: 58px;
  padding: 10px 16px;
}

.row + .row {
  border-top: 1px solid var(--border);
}

.row-title {
  font-size: 13px;
  font-weight: 500;
}

.row-sub {
  margin-top: 2px;
  font-size: 11.5px;
  color: var(--text-3);
}

.ctrl {
  display: flex;
  align-items: center;
  gap: 12px;
  flex: none;
  width: 236px;
}

.ctrl .range {
  flex: 1;
}

.val {
  width: 44px;
  flex: none;
  text-align: right;
  font-family: var(--font-mono);
  font-size: 11.5px;
  color: var(--text-2);
  font-variant-numeric: tabular-nums;
}

.font-input {
  width: 300px;
  flex: none;
  height: 32px;
  font-size: 11.5px;
}

/* ---------- actions ---------- */

.actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 28px;
}

.actions .spacer {
  flex: 1;
}

.save-hint {
  font-size: 11.5px;
  color: var(--text-3);
}

.save-hint.applied {
  color: var(--text-2);
}

.save-hint.error {
  color: #b3261e;
}
</style>
