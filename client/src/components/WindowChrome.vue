<script setup lang="ts">
import { onMounted, onUnmounted } from 'vue'
import { postToShell } from '../shell'

/**
 * 无边框窗口的右上角控制（仅在 WinkyIME.exe 壳里渲染）。
 * 拖动：在向导头部或设置中心品牌区按下左键时，请壳接管窗口移动。
 */

function onMouseDown(e: MouseEvent) {
  if (e.button !== 0) return
  const target = e.target as HTMLElement | null
  if (!target) return
  if (target.closest('button, a, input, label, select, textarea')) return
  if (target.closest('.win-head, .side-brand')) {
    e.preventDefault()
    postToShell('win:drag')
  }
}

onMounted(() => window.addEventListener('mousedown', onMouseDown))
onUnmounted(() => window.removeEventListener('mousedown', onMouseDown))
</script>

<template>
  <div class="chrome" aria-label="窗口控制">
    <button type="button" class="chrome-btn" aria-label="最小化" @click="postToShell('win:minimize')">
      <svg viewBox="0 0 12 12" width="12" height="12" aria-hidden="true">
        <path d="M2 6h8" stroke="currentColor" stroke-width="1.1" stroke-linecap="round" />
      </svg>
    </button>
    <button type="button" class="chrome-btn close" aria-label="关闭" @click="postToShell('win:close')">
      <svg viewBox="0 0 12 12" width="12" height="12" aria-hidden="true">
        <path d="M2.6 2.6l6.8 6.8M9.4 2.6l-6.8 6.8" stroke="currentColor" stroke-width="1.1" stroke-linecap="round" />
      </svg>
    </button>
  </div>
</template>

<style scoped>
.chrome {
  position: fixed;
  top: 0;
  right: 0;
  z-index: 50;
  display: flex;
  align-items: center;
  gap: 2px;
  height: 40px;
  padding-right: 8px;
}

.chrome-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 32px;
  height: 28px;
  border: 0;
  border-radius: 7px;
  background: transparent;
  color: var(--text-2);
  transition: background-color 0.12s ease, color 0.12s ease;
}

.chrome-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}

.chrome-btn.close:hover {
  background: #e81123;
  color: #ffffff;
}
</style>
