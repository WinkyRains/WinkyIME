<script setup lang="ts">
defineProps<{
  modelValue: string | boolean
  options: { value: string | boolean; label: string }[]
  ariaLabel?: string
}>()

const emit = defineEmits<{
  (e: 'update:modelValue', v: string | boolean): void
}>()
</script>

<template>
  <div class="seg" role="tablist" :aria-label="ariaLabel">
    <button
      v-for="opt in options"
      :key="opt.value"
      type="button"
      role="tab"
      class="seg-btn"
      :class="{ active: modelValue === opt.value }"
      :aria-selected="modelValue === opt.value"
      @click="emit('update:modelValue', opt.value)"
    >
      {{ opt.label }}
    </button>
  </div>
</template>

<style scoped>
.seg {
  display: inline-flex;
  padding: 2px;
  gap: 2px;
  border-radius: 9px;
  background: #f0f0f2;
}

.seg-btn {
  height: 28px;
  padding: 0 14px;
  border: 0;
  border-radius: 7px;
  background: transparent;
  font-size: 12.5px;
  color: var(--text-2);
  transition: background-color 0.12s ease, color 0.12s ease, box-shadow 0.12s ease;
}

.seg-btn:hover {
  color: var(--text);
}

.seg-btn.active {
  background: #ffffff;
  color: var(--text);
  font-weight: 500;
  box-shadow: 0 1px 2px rgba(0, 0, 0, 0.12), 0 0 0 0.5px rgba(0, 0, 0, 0.04);
}
</style>
