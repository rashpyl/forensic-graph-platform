<script setup lang="ts">
import { computed, ref, watch } from 'vue'

import { eventsApi } from '@/services/eventsApi'
import { formatApiError } from '@/services/apiError'
import { formatDateTimeEU } from '@/composables/useDateTime'
import type { EventForecastDto } from '@/types/api'
import ForecastDetails from './ForecastDetails.vue'

/** "Possible next event" in the event panel: the forecast for this event's case. */
const props = defineProps<{
  eventId: string
  /** Changes when the event's links change: the forecast may have become stale. */
  refreshKey: number
}>()

const data = ref<EventForecastDto | null>(null)
const loadError = ref<string | null>(null)
let request = 0

async function load(): Promise<void> {
  const current = ++request
  loadError.value = null
  try {
    const result = await eventsApi.forecast(props.eventId)
    if (current === request) data.value = result
  } catch (err) {
    if (current === request) loadError.value = formatApiError(err)
  }
}

watch(
  () => [props.eventId, props.refreshKey],
  ([id], old) => {
    if (id !== old?.[0]) data.value = null
    void load()
  },
  { immediate: true },
)

const graphLink = computed(() => {
  const ids = data.value?.forecast?.caseEventIds
  return { path: '/graph', query: { node: `event:${ids?.at(-1) ?? props.eventId}`, depth: '2', future: '1' } }
})
</script>

<template>
  <section class="panel-section next-event">
    <h3 class="section-title">Possible next event</h3>
    <p class="hint">
      A forecast for this case, learned from how all cases with linked events went on. A
      hypothesis to check, not a recorded event.
    </p>
    <div v-if="loadError" class="form-error">{{ loadError }}</div>
    <div v-else-if="!data" class="muted">Loading the forecast…</div>
    <div v-else-if="!data.run" class="muted">No forecast has been computed yet.</div>
    <div v-else-if="!data.forecast" class="muted">
      This case had fewer than two linked events when the forecast was made
      ({{ formatDateTimeEU(data.run.asOf) }}).
    </div>
    <template v-else>
      <ForecastDetails :forecast="data.forecast" :run="data.run" />
      <RouterLink v-if="data.forecast.isLikely" :to="graphLink" class="link">Show in the graph</RouterLink>
    </template>
    <div v-if="data?.run" class="footer">
      Computed {{ formatDateTimeEU(data.run.computedAt) }} · learned from {{ data.run.nextEvents }} past next events
    </div>
  </section>
</template>

<style scoped>
.next-event { display: flex; flex-direction: column; gap: 8px; }
.section-title {
  font-size: 0.8rem;
  color: #a5b4fc;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  margin: 0;
  font-weight: 600;
}
.hint { margin: 0; color: #94a3b8; font-size: 0.75rem; }
.muted { color: #94a3b8; font-style: italic; font-size: 0.85rem; }
.form-error { color: #fca5a5; font-size: 0.8rem; }
.link { color: #a5b4fc; font-size: 0.8rem; align-self: flex-start; }
.footer { color: #64748b; font-size: 0.7rem; }
</style>
