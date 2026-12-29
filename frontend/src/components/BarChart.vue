<script setup lang="ts">
import { computed } from 'vue'

/**
 * A small single-series column chart in plain HTML: one hue, 4 px rounded tops on a common
 * baseline, 2 px gaps, a recessive axis. Every column shows its label and value on hover
 * (`title`) and in the accessible name. `highlight` marks columns in a stronger shade
 * (e.g. the busiest hours); `labelEvery` thins the axis labels of long series.
 */
const props = withDefaults(
  defineProps<{
    labels: string[]
    values: number[]
    /** Indexes drawn in the stronger shade. */
    highlight?: number[]
    labelEvery?: number
    height?: number
    /** Unit in the hover text, e.g. "events". */
    unit?: string
    /** Full label in the hover text when the axis label is shortened. */
    titles?: string[]
  }>(),
  { highlight: () => [], labelEvery: 1, height: 120, unit: 'events', titles: undefined },
)

const max = computed(() => Math.max(1, ...props.values))
const strong = computed(() => new Set(props.highlight))
</script>

<template>
  <div class="bar-chart" role="img" :aria-label="labels.map((l, i) => `${titles?.[i] ?? l}: ${values[i]}`).join(', ')">
    <div class="plot" :style="{ height: `${height}px` }">
      <div
        v-for="(v, i) in values"
        :key="i"
        class="col"
        :title="`${titles?.[i] ?? labels[i]}: ${v} ${unit}`"
      >
        <div
          class="bar"
          :class="{ strong: strong.has(i), empty: v === 0 }"
          :style="{ height: v === 0 ? '0' : `max(2px, ${(v / max) * 100}%)` }"
        />
      </div>
    </div>
    <div class="axis">
      <span v-for="(l, i) in labels" :key="i" class="tick">{{ i % labelEvery === 0 ? l : '' }}</span>
    </div>
  </div>
</template>

<style scoped>
.bar-chart {
  width: 100%;
}
.plot {
  display: flex;
  align-items: flex-end;
  gap: 2px;
  border-bottom: 1px solid #3b4060;
}
.col {
  flex: 1;
  height: 100%;
  display: flex;
  align-items: flex-end;
  cursor: default;
}
.col:hover .bar {
  filter: brightness(1.25);
}
.bar {
  width: 100%;
  background: #6366f1;
  border-radius: 4px 4px 0 0;
}
.bar.strong {
  background: #a5b4fc;
}
.axis {
  display: flex;
  gap: 2px;
  margin-top: 4px;
}
.tick {
  flex: 1;
  min-width: 0;
  overflow: visible;
  white-space: nowrap;
  font-size: 0.68rem;
  color: #94a3b8;
}
</style>
