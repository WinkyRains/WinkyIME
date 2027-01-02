<script setup lang="ts">
import { ref } from 'vue'
import WMark from '../components/WMark.vue'
import ThemePage from './settings/ThemePage.vue'
import ShortcutsPage from './settings/ShortcutsPage.vue'
import AboutPage from './settings/AboutPage.vue'

type PageId = 'theme' | 'shortcuts' | 'about'

const q = new URLSearchParams(location.search).get('page')
const page = ref<PageId>(q === 'theme' || q === 'shortcuts' || q === 'about' ? q : 'theme')
const toast = ref('')
let toastTimer = 0

function notify(msg: string) {
  toast.value = msg
  window.clearTimeout(toastTimer)
  toastTimer = window.setTimeout(() => (toast.value = ''), 2400)
}

/**
 * 侧边栏目前只暴露「主题 / 快捷键 / 关于」三项。
 * 方案、输入习惯、用户词典、高级等栏目后续接入时再追加到这里。
 */
const nav: { id: PageId; label: string }[] = [
  { id: 'theme', label: '主题' },
  { id: 'shortcuts', label: '快捷键' },
  { id: 'about', label: '关于' },
]
</script>

<template>
  <section class="win settings" aria-label="WinkyIME 设置中心">
    <aside class="side">
      <div class="side-brand">
        <WMark :size="24" />
        <span>WinkyIME</span>
      </div>

      <nav class="nav" aria-label="设置分类">
        <button
          v-for="item in nav"
          :key="item.id"
          type="button"
          class="nav-item"
          :class="{ active: page === item.id }"
          :aria-current="page === item.id ? 'page' : undefined"
          @click="page = item.id"
        >
          <svg v-if="item.id === 'theme'" class="nav-icon" viewBox="0 0 16 16" aria-hidden="true">
            <circle cx="8" cy="8" r="5.6" fill="none" stroke="currentColor" stroke-width="1.4" />
            <path d="M8 2.4a5.6 5.6 0 0 0 0 11.2z" fill="currentColor" />
          </svg>
          <svg
            v-else-if="item.id === 'shortcuts'"
            class="nav-icon"
            viewBox="0 0 16 16"
            aria-hidden="true"
          >
            <rect x="2.2" y="4.4" width="11.6" height="7.2" rx="2" fill="none" stroke="currentColor" stroke-width="1.4" />
            <circle cx="5.4" cy="7.2" r="0.85" fill="currentColor" />
            <circle cx="8" cy="7.2" r="0.85" fill="currentColor" />
            <circle cx="10.6" cy="7.2" r="0.85" fill="currentColor" />
            <path d="M5.6 9.7h4.8" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" />
          </svg>
          <svg v-else class="nav-icon" viewBox="0 0 16 16" aria-hidden="true">
            <circle cx="8" cy="8" r="5.6" fill="none" stroke="currentColor" stroke-width="1.4" />
            <path d="M8 7.1v3.3" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" />
            <circle cx="8" cy="5" r="0.85" fill="currentColor" />
          </svg>
          <span>{{ item.label }}</span>
        </button>
      </nav>

      <div class="side-foot">开发预览版</div>
    </aside>

    <main class="main">
      <Transition name="page" mode="out-in">
        <ThemePage v-if="page === 'theme'" key="theme" @notify="notify" />
        <ShortcutsPage v-else-if="page === 'shortcuts'" key="shortcuts" @notify="notify" />
        <AboutPage v-else key="about" @notify="notify" />
      </Transition>
    </main>

    <Transition name="toast">
      <div v-if="toast" class="toast" role="status">{{ toast }}</div>
    </Transition>
  </section>
</template>

<style scoped>
.win {
  position: relative;
  display: flex;
  width: 960px;
  height: 620px;
  border-radius: 14px;
  background: var(--bg);
  box-shadow: 0 1px 0 rgba(255, 255, 255, 0.6) inset, 0 24px 60px -24px rgba(0, 0, 0, 0.32),
    0 2px 6px rgba(0, 0, 0, 0.06);
  overflow: hidden;
}

/* ---------- sidebar ---------- */

.side {
  width: 212px;
  flex: none;
  display: flex;
  flex-direction: column;
  padding: 22px 12px 16px;
  background: #fafafb;
  border-right: 1px solid var(--border);
}

.side-brand {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 0 10px;
  margin-bottom: 22px;
  font-size: 14px;
  font-weight: 650;
  letter-spacing: -0.01em;
}

.nav {
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.nav-item {
  display: flex;
  align-items: center;
  gap: 10px;
  height: 34px;
  padding: 0 10px;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: var(--text-2);
  font-size: 13px;
  text-align: left;
  transition: background-color 0.12s ease, color 0.12s ease;
}

.nav-icon {
  width: 16px;
  height: 16px;
  flex: none;
}

.nav-item:hover {
  background: #f0f0f2;
  color: var(--text);
}

.nav-item.active {
  background: #111111;
  color: #ffffff;
  font-weight: 500;
}

.side-foot {
  margin-top: auto;
  padding: 0 10px;
  font-size: 11px;
  color: var(--text-3);
}

/* ---------- main ---------- */

.main {
  flex: 1;
  min-width: 0;
  overflow-y: auto;
}

.toast {
  position: absolute;
  left: 50%;
  bottom: 22px;
  transform: translateX(-50%);
  padding: 8px 16px;
  border-radius: 999px;
  background: rgba(17, 17, 17, 0.92);
  color: #ffffff;
  font-size: 12px;
  white-space: nowrap;
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.18);
  pointer-events: none;
}

.toast-enter-active,
.toast-leave-active {
  transition: opacity 0.18s ease, transform 0.18s ease;
}

.toast-enter-from,
.toast-leave-to {
  opacity: 0;
  transform: translate(-50%, 6px);
}

.page-enter-active,
.page-leave-active {
  transition: opacity 0.14s ease, transform 0.14s ease;
}

.page-enter-from {
  opacity: 0;
  transform: translateY(4px);
}

.page-leave-to {
  opacity: 0;
}
</style>
