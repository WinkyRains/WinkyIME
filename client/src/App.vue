<script setup lang="ts">
import { ref } from 'vue'
import SetupWizard from './views/SetupWizard.vue'
import SettingsApp from './views/SettingsApp.vue'
import WindowChrome from './components/WindowChrome.vue'
import { inShell } from './shell'

type Mode = 'setup' | 'installed' | 'settings'

const q = new URLSearchParams(location.search).get('mode')
const mode = ref<Mode>(q === 'setup' || q === 'installed' || q === 'settings' ? q : 'setup')

const tabs: { value: Mode; label: string }[] = [
  { value: 'setup', label: '安装引导' },
  { value: 'installed', label: '已安装状态' },
  { value: 'settings', label: '设置中心' },
]
</script>

<template>
  <div class="stage" :class="{ shell: inShell }">
    <WindowChrome v-if="inShell" />

    <nav v-if="!inShell" class="proto" aria-label="原型切换">
      <span class="proto-label">界面原型</span>
      <button
        v-for="t in tabs"
        :key="t.value"
        type="button"
        class="proto-btn"
        :class="{ active: mode === t.value }"
        :aria-pressed="mode === t.value"
        @click="mode = t.value"
      >
        {{ t.label }}
      </button>
    </nav>

    <Transition name="win" mode="out-in">
      <SetupWizard v-if="mode === 'setup'" key="setup" @open-settings="mode = 'settings'" />
      <SetupWizard v-else-if="mode === 'installed'" key="installed" :initial-installed="true" @open-settings="mode = 'settings'" />
      <SettingsApp v-else key="settings" />
    </Transition>
  </div>
</template>

<style scoped>
.stage {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: flex-start;
  min-height: 100vh;
  padding: 74px 24px 48px;
}

.stage.shell {
  min-height: 100vh;
  padding: 0;
}

.proto {
  position: fixed;
  top: 18px;
  left: 50%;
  transform: translateX(-50%);
  z-index: 20;
  display: inline-flex;
  align-items: center;
  gap: 2px;
  padding: 4px;
  border: 1px solid rgba(0, 0, 0, 0.06);
  border-radius: 999px;
  background: rgba(255, 255, 255, 0.86);
  box-shadow: 0 6px 20px rgba(0, 0, 0, 0.08);
  backdrop-filter: blur(10px);
}

.proto-label {
  padding: 0 10px 0 12px;
  font-size: 11.5px;
  color: var(--text-3);
  letter-spacing: 0.02em;
}

.proto-btn {
  height: 26px;
  padding: 0 12px;
  border: 0;
  border-radius: 999px;
  background: transparent;
  font-size: 12px;
  color: var(--text-2);
  transition: background-color 0.12s ease, color 0.12s ease;
}

.proto-btn:hover {
  color: var(--text);
}

.proto-btn.active {
  background: #111111;
  color: #ffffff;
  font-weight: 500;
}

.win-enter-active,
.win-leave-active {
  transition: opacity 0.18s ease, transform 0.18s ease;
}

.win-enter-from {
  opacity: 0;
  transform: translateY(8px) scale(0.995);
}

.win-leave-to {
  opacity: 0;
  transform: translateY(-4px);
}
</style>
