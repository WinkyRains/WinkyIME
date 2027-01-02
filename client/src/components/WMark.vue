<script setup lang="ts">
withDefaults(
  defineProps<{
    size?: number
    tone?: 'tile' | 'invert' | 'plain'
  }>(),
  { size: 18, tone: 'tile' },
)

const points = '2.232,3.626 5.312,11.978 8,3.626 10.688,11.978 13.782,3.626'
</script>

<template>
  <svg
    v-if="tone === 'plain'"
    :width="size"
    :height="size"
    viewBox="0 0 16 16"
    fill="none"
    aria-hidden="true"
    class="wmark"
  >
    <polyline
      :points="points"
      stroke="currentColor"
      stroke-width="1.45"
      stroke-linecap="round"
      stroke-linejoin="round"
    />
  </svg>
  <svg
    v-else
    :width="size"
    :height="size"
    viewBox="0 0 16 16"
    fill="none"
    aria-hidden="true"
    class="wmark"
  >
    <rect x="0" y="0" width="16" height="16" rx="3.2" :fill="tone === 'invert' ? '#111111' : '#f1f1f3'" />
    <polyline
      :points="points"
      stroke-width="1.45"
      stroke-linecap="round"
      stroke-linejoin="round"
      :style="{ stroke: tone === 'invert' ? '#ffffff' : '#111111' }"
    />
  </svg>
</template>

<style scoped>
.wmark {
  display: block;
  flex: none;
}
</style>
