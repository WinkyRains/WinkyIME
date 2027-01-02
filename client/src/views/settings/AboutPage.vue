<script setup lang="ts">
import WMark from '../../components/WMark.vue'

defineEmits<{ (e: 'notify', msg: string): void }>()

const links = [
  { label: '许可协议', value: 'GPL-3.0', href: 'https://www.gnu.org/licenses/gpl-3.0.txt' },
  { label: '项目主页', value: 'github.com/WinkyRains/WinkyIME', href: 'https://github.com/WinkyRains/WinkyIME' },
  { label: '问题反馈', value: 'GitHub Issues', href: 'https://github.com/WinkyRains/WinkyIME/issues' },
]
</script>

<template>
  <div class="page">
    <header class="hero">
      <WMark :size="64" tone="invert" />
      <div>
        <h1>WinkyIME</h1>
        <p class="tag">轻量、安静的简体中文输入法</p>
      </div>
    </header>

    <p class="intro">
      只做一件事：让默认设置就好用。简体拼音开箱即用，候选窗是磨砂玻璃，没有多余的功能和入口。
    </p>

    <div class="card rows">
      <a
        v-for="l in links"
        :key="l.label"
        class="row link"
        :href="l.href"
        target="_blank"
        rel="noreferrer"
      >
        <span class="row-title">{{ l.label }}</span>
        <span class="row-right">
          <span class="row-value">{{ l.value }}</span>
          <svg viewBox="0 0 16 16" width="13" height="13" aria-hidden="true">
            <path
              d="M4.5 11.5l7-7M6.2 4.5h5.3v5.3"
              fill="none"
              stroke="currentColor"
              stroke-width="1.4"
              stroke-linecap="round"
              stroke-linejoin="round"
            />
          </svg>
        </span>
      </a>

      <div class="row">
        <span class="row-title">开源组件</span>
        <span class="row-value">Weasel 0.18.0 · librime 1.18.0 · Mochi Mono</span>
      </div>

      <div class="row">
        <span class="row-title">版本</span>
        <span class="row-value">v1.0.1</span>
      </div>
    </div>

    <p class="footnote">
      WinkyIME 以 GPL-3.0 开源，源码与改动全部公开在 GitHub 上。
    </p>
  </div>
</template>

<style scoped>
.page {
  padding: 38px 52px 44px;
}

.hero {
  display: flex;
  align-items: center;
  gap: 18px;
}

.hero h1 {
  font-size: 24px;
  font-weight: 650;
  letter-spacing: -0.02em;
  line-height: 1.15;
}

.tag {
  margin-top: 3px;
  font-size: 13px;
  color: var(--text-2);
}

.intro {
  margin-top: 22px;
  max-width: 520px;
  font-size: 13.5px;
  line-height: 1.75;
  color: var(--text-2);
}

.rows {
  margin-top: 22px;
  overflow: hidden;
}

.row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 24px;
  min-height: 48px;
  padding: 10px 16px;
  font-size: 13px;
  text-decoration: none;
  color: var(--text);
}

.row + .row {
  border-top: 1px solid var(--border);
}

.row-title {
  font-weight: 500;
  white-space: nowrap;
}

.row-value {
  font-size: 12px;
  color: var(--text-2);
  text-align: right;
}

.link {
  transition: background-color 0.12s ease;
}

.link:hover {
  background: var(--bg-subtle);
}

.link:hover .row-value {
  color: var(--text);
}

.row-right {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: var(--text-3);
}

.link:hover .row-right {
  color: var(--text);
}

.footnote {
  margin-top: 18px;
  max-width: 560px;
  font-size: 11.5px;
  line-height: 1.7;
  color: var(--text-3);
}
</style>
