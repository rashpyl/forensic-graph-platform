<script setup lang="ts">
import { computed, ref, watch } from 'vue'

import { eventsApi } from '@/services/eventsApi'
import { formatApiError } from '@/services/apiError'
import { formatDateEU } from '@/composables/useDateTime'
import { labelForEventType } from '@/composables/useEventType'
import { useUiStore } from '@/stores/ui'
import type { CaseDto, EventType } from '@/types/api'
import BarChart from './BarChart.vue'

/**
 * Case analysis in the event panel: the events joined to this one by recorded links,
 * directly or through other events (GET /api/events/{id}/case), described by time of day,
 * weekday, place and type. Descriptive only: it shows when and where the case's events
 * happened, it does not predict the next one. Times are in the viewer's time zone, like
 * every time in the application.
 */
const props = defineProps<{
  eventId: string
  /** Changes when the event's links change, so the case is loaded again. */
  refreshKey: number
}>()

const uiStore = useUiStore()
const data = ref<CaseDto | null>(null)
const isLoading = ref(false)
const loadError = ref<string | null>(null)
let request = 0

const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']
const HOURS = Array.from({ length: 24 }, (_, h) => String(h).padStart(2, '0'))
const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone

async function load(): Promise<void> {
  const current = ++request
  isLoading.value = true
  loadError.value = null
  try {
    const result = await eventsApi.case(props.eventId)
    if (current === request) data.value = result
  } catch (err) {
    if (current === request) loadError.value = formatApiError(err)
  } finally {
    if (current === request) isLoading.value = false
  }
}

watch(() => [props.eventId, props.refreshKey], () => void load(), { immediate: true })

const events = computed(() => data.value?.events ?? [])
const dates = computed(() => events.value.map((e) => new Date(e.occurredAt)))

const hours = computed(() => {
  const counts = new Array<number>(24).fill(0)
  for (const d of dates.value) counts[d.getHours()]!++
  return counts
})

const weekdays = computed(() => {
  const counts = new Array<number>(7).fill(0)
  for (const d of dates.value) counts[(d.getDay() + 6) % 7]!++ // Monday first
  return counts
})

/**
 * Bins with at least 2 events and at least twice as many as an even spread over all bins
 * would give: where the activity concentrates.
 */
function busy(counts: number[]): number[] {
  const total = counts.reduce((a, b) => a + b, 0)
  const threshold = Math.max(2, (2 * total) / counts.length)
  return counts.flatMap((c, i) => (c >= threshold ? [i] : []))
}

const busyHours = computed(() => busy(hours.value))
const busyWeekdays = computed(() => busy(weekdays.value))

/** Busy hours as ranges of consecutive hours: "08:00–09:59, 19:00–19:59". */
const busyHoursText = computed(() => {
  const ranges: [number, number][] = []
  for (const h of busyHours.value) {
    const last = ranges.at(-1)
    if (last && last[1] === h - 1) last[1] = h
    else ranges.push([h, h])
  }
  return ranges.map(([a, b]) => `${HOURS[a]}:00–${HOURS[b]}:59`).join(', ')
})

const places = computed(() => {
  const byPlace = new Map<string, { address: string; count: number }>()
  for (const e of events.value) {
    const key = e.locationId ?? e.address ?? 'unknown'
    const entry = byPlace.get(key) ?? { address: e.address ?? 'No address', count: 0 }
    entry.count++
    byPlace.set(key, entry)
  }
  return [...byPlace.values()].sort((a, b) => b.count - a.count || a.address.localeCompare(b.address))
})

const types = computed(() => {
  const counts = new Map<EventType, number>()
  for (const e of events.value) counts.set(e.eventType, (counts.get(e.eventType) ?? 0) + 1)
  return [...counts.entries()].sort((a, b) => b[1] - a[1])
})

const span = computed(() => {
  if (!events.value.length) return ''
  const first = events.value[0]!.occurredAt
  const last = events.value.at(-1)!.occurredAt
  const days = Math.round((Date.parse(last) - Date.parse(first)) / 86_400_000)
  return `${formatDateEU(first)} – ${formatDateEU(last)} (${days} days)`
})

const mappable = computed(() => events.value.filter((e) => e.latitude !== null && e.longitude !== null))

function showOnMap(): void {
  uiStore.showCaseOnMap(
    props.eventId,
    mappable.value.map((e) => ({ id: e.id, lat: e.latitude!, lng: e.longitude!, title: e.title })),
  )
}
</script>

<template>
  <section class="panel-section case">
    <h3 class="section-title">Case analysis</h3>
    <p class="hint">
      All events joined to this one by recorded links, directly or through other events.
      When and where they happened; times in {{ timeZone }}.
    </p>

    <div v-if="isLoading && !data" class="muted">Loading the case…</div>
    <div v-else-if="loadError" class="form-error small">{{ loadError }}</div>

    <template v-else-if="data && events.length > 1">
      <div class="summary">
        <strong>{{ events.length }} events</strong>, {{ data.links }} links · {{ span }}
        <span v-if="data.truncated" class="warn">(only the first {{ events.length }} events)</span>
      </div>
      <div class="chips">
        <span v-for="[type, count] in types" :key="type" class="chip">{{ labelForEventType(type) }} {{ count }}</span>
      </div>

      <div class="block">
        <div class="block-title">
          Hour of day
          <span v-if="busyHoursText" class="busy">most at {{ busyHoursText }}</span>
        </div>
        <BarChart :labels="HOURS" :values="hours" :highlight="busyHours" :label-every="3" :height="56"
          :titles="HOURS.map((h) => `${h}:00–${h}:59`)" />
      </div>

      <div class="block">
        <div class="block-title">
          Weekday
          <span v-if="busyWeekdays.length" class="busy">most on {{ busyWeekdays.map((d) => WEEKDAYS[d]).join(', ') }}</span>
        </div>
        <BarChart :labels="WEEKDAYS" :values="weekdays" :highlight="busyWeekdays" :height="44" />
      </div>

      <div class="block">
        <div class="block-title">Places ({{ places.length }})</div>
        <ul class="places">
          <li v-for="p in places.slice(0, 5)" :key="p.address">
            <span class="addr">{{ p.address }}</span><span class="count">{{ p.count }}</span>
          </li>
        </ul>
        <div v-if="places.length > 5" class="muted small">and {{ places.length - 5 }} more</div>
      </div>

      <button class="btn small ghost" :disabled="!mappable.length" @click="showOnMap">Show the case on the map</button>
    </template>
  </section>
</template>

<style scoped>
.case { display: flex; flex-direction: column; gap: 8px; }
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
.muted.small { font-size: 0.75rem; }
.form-error { color: #fca5a5; font-size: 0.8rem; }
.summary { font-size: 0.85rem; color: #e2e8f0; }
.warn { color: #fbbf24; }
.chips { display: flex; flex-wrap: wrap; gap: 4px; }
.chip {
  padding: 1px 8px;
  border: 1px solid #3b4060;
  border-radius: 12px;
  font-size: 0.72rem;
  color: #cbd5e1;
}
.block { display: flex; flex-direction: column; gap: 4px; }
.block-title { font-size: 0.75rem; color: #cbd5e1; display: flex; gap: 8px; align-items: baseline; }
.busy { color: #a5b4fc; }
.places { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 2px; }
.places li { display: flex; justify-content: space-between; gap: 8px; font-size: 0.78rem; color: #e2e8f0; }
.addr { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.count { color: #94a3b8; }
.btn {
  align-self: flex-start;
  padding: 4px 10px;
  border-radius: 6px;
  border: 1px solid #2d3148;
  background: #232735;
  color: #e2e8f0;
  font-size: 0.8rem;
  cursor: pointer;
}
.btn:hover:not(:disabled) { background: #2d3148; }
.btn:disabled { opacity: 0.5; cursor: not-allowed; }
</style>
