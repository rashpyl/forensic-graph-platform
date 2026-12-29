<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'

import { statisticsApi } from '@/services/statisticsApi'
import { formatApiError } from '@/services/apiError'
import { labelForEventType } from '@/composables/useEventType'
import { colorForSeverity, labelForSeverity } from '@/composables/useSeverity'
import { useUiStore } from '@/stores/ui'
import BarChart from '@/components/BarChart.vue'
import type { HotspotDto, StatisticsDto } from '@/types/api'

/**
 * Statistics module (specification §3.4): totals, events by type, by severity and per
 * month, the places with most events, the persons with most connections (degree) and the
 * connected components of the network. An optional period (dates, `to` inclusive here and
 * sent as the next midnight) limits the event figures; the network figures always cover
 * the whole database.
 */
const router = useRouter()
const uiStore = useUiStore()

const stats = ref<StatisticsDto | null>(null)
const isLoading = ref(false)
const loadError = ref<string | null>(null)
const fromDate = ref('')
const toDate = ref('')
let request = 0

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

async function load(): Promise<void> {
  const current = ++request
  isLoading.value = true
  loadError.value = null
  try {
    // Dates are taken as UTC days: from its midnight up to the midnight after `to`.
    const from = fromDate.value ? `${fromDate.value}T00:00:00Z` : undefined
    let to: string | undefined
    if (toDate.value) {
      const next = new Date(`${toDate.value}T00:00:00Z`)
      next.setUTCDate(next.getUTCDate() + 1)
      to = next.toISOString()
    }
    const result = await statisticsApi.get(from, to)
    if (current === request) stats.value = result
  } catch (err) {
    if (current === request) loadError.value = formatApiError(err)
  } finally {
    if (current === request) isLoading.value = false
  }
}

function resetPeriod(): void {
  fromDate.value = ''
  toDate.value = ''
  void load()
}

onMounted(load)

const maxType = computed(() => Math.max(1, ...(stats.value?.byType.map((t) => t.count) ?? [])))
const maxSeverity = computed(() => Math.max(1, ...(stats.value?.bySeverity.map((s) => s.count) ?? [])))

const monthLabels = computed(() =>
  (stats.value?.monthly ?? []).map((m) => {
    const [y, mo] = m.month.split('-')
    return mo === '01' || m === stats.value!.monthly[0] ? `${MONTHS[Number(mo) - 1]} ${y}` : MONTHS[Number(mo) - 1]!
  }),
)
const monthTitles = computed(() =>
  (stats.value?.monthly ?? []).map((m) => {
    const [y, mo] = m.month.split('-')
    return `${MONTHS[Number(mo) - 1]} ${y}`
  }),
)
const monthLabelEvery = computed(() => Math.max(1, Math.ceil((stats.value?.monthly.length ?? 0) / 12)))

function sizeLabel(from: number, to: number | null | undefined): string {
  if (to == null) return `${from} or more`
  return from === to ? `${from}` : `${from}–${to}`
}

function percent(part: number, whole: number): string {
  return whole ? `${((part / whole) * 100).toFixed(1)} %` : '–'
}

function openPlace(h: HotspotDto): void {
  uiStore.saveMapView({ lat: h.latitude, lng: h.longitude, zoom: 17 })
  void router.push('/')
}
</script>

<template>
  <div class="stats-view">
    <header class="page-header">
      <h1>Statistics</h1>
      <form class="period" @submit.prevent="load">
        <label>From <input v-model="fromDate" type="date" /></label>
        <label>To <input v-model="toDate" type="date" /></label>
        <button class="btn primary" type="submit" :disabled="isLoading">Apply</button>
        <button v-if="fromDate || toDate" class="btn ghost" type="button" @click="resetPeriod">All time</button>
      </form>
    </header>

    <div v-if="loadError" class="status error">Could not load the statistics: {{ loadError }}</div>
    <div v-else-if="isLoading && !stats" class="status">Loading statistics…</div>

    <template v-if="stats">
      <section class="tiles" :class="{ stale: isLoading }">
        <div class="tile">
          <div class="tile-value">{{ stats.totals.events.toLocaleString('en') }}</div>
          <div class="tile-label">Events{{ stats.from || stats.to ? ' in the period' : '' }}</div>
        </div>
        <div class="tile">
          <div class="tile-value">{{ stats.totals.persons.toLocaleString('en') }}</div>
          <div class="tile-label">Persons</div>
        </div>
        <div class="tile">
          <div class="tile-value">{{ stats.totals.locations.toLocaleString('en') }}</div>
          <div class="tile-label">Places</div>
        </div>
        <div class="tile">
          <div class="tile-value">{{ stats.totals.eventLinks.toLocaleString('en') }}</div>
          <div class="tile-label">Event links</div>
        </div>
        <div class="tile">
          <div class="tile-value">{{ stats.totals.associations.toLocaleString('en') }}</div>
          <div class="tile-label">Associations</div>
        </div>
      </section>

      <div class="grid" :class="{ stale: isLoading }">
        <section class="card">
          <h2>Events by type</h2>
          <div v-if="!stats.byType.length" class="muted">No events in the period.</div>
          <div v-for="t in stats.byType" :key="t.type" class="hbar" :title="`${labelForEventType(t.type)}: ${t.count} events`">
            <span class="hbar-label">{{ labelForEventType(t.type) }}</span>
            <span class="hbar-track"><span class="hbar-fill" :style="{ width: `${(t.count / maxType) * 100}%` }" /></span>
            <span class="hbar-value">{{ t.count.toLocaleString('en') }}</span>
          </div>
        </section>

        <section class="card">
          <h2>Events by severity</h2>
          <div v-if="!stats.bySeverity.length" class="muted">No events in the period.</div>
          <div v-for="s in stats.bySeverity" :key="s.severity" class="hbar" :title="`${labelForSeverity(s.severity)}: ${s.count} events`">
            <span class="hbar-label"><span class="dot" :style="{ background: colorForSeverity(s.severity) }" />{{ s.severity }} — {{ labelForSeverity(s.severity) }}</span>
            <span class="hbar-track"><span class="hbar-fill" :style="{ width: `${(s.count / maxSeverity) * 100}%` }" /></span>
            <span class="hbar-value">{{ s.count.toLocaleString('en') }}</span>
          </div>
        </section>

        <section class="card wide">
          <h2>Events per month <span class="note">UTC months</span></h2>
          <div v-if="!stats.monthly.length" class="muted">No events in the period.</div>
          <BarChart v-else :labels="monthLabels" :values="stats.monthly.map((m) => m.count)" :titles="monthTitles"
            :label-every="monthLabelEvery" :height="160" />
        </section>

        <section class="card wide">
          <h2>Hotspots <span class="note">places with most events</span></h2>
          <div v-if="!stats.hotspots.length" class="muted">No events with a place in the period.</div>
          <table v-else class="table">
            <thead>
              <tr><th>Place</th><th class="num">Events</th><th>Most common type</th><th /></tr>
            </thead>
            <tbody>
              <tr v-for="h in stats.hotspots" :key="h.locationId">
                <td>{{ h.address ?? `${h.latitude.toFixed(5)}, ${h.longitude.toFixed(5)}` }}</td>
                <td class="num">{{ h.events }}</td>
                <td>{{ labelForEventType(h.topType) }}</td>
                <td class="actions"><button class="link-btn" @click="openPlace(h)">Map</button></td>
              </tr>
            </tbody>
          </table>
        </section>

        <section class="card wide">
          <h2>Most connected persons <span class="note">whole database · degree = events + associations, officer roles not counted</span></h2>
          <div v-if="!stats.centralPersons.length" class="muted">No persons with events or associations.</div>
          <table v-else class="table">
            <thead>
              <tr><th>Person</th><th class="num">Events</th><th class="num">Associations</th><th class="num">Degree</th><th /></tr>
            </thead>
            <tbody>
              <tr v-for="p in stats.centralPersons" :key="p.personId">
                <td>{{ p.name }}</td>
                <td class="num">{{ p.events }}</td>
                <td class="num">{{ p.associations }}</td>
                <td class="num"><strong>{{ p.degree }}</strong></td>
                <td class="actions">
                  <RouterLink class="link-btn" :to="{ path: '/persons', query: { person: p.personId } }">Person</RouterLink>
                  <RouterLink class="link-btn" :to="{ path: '/graph', query: { node: `person:${p.personId}` } }">Graph</RouterLink>
                </td>
              </tr>
            </tbody>
          </table>
        </section>

        <section class="card wide">
          <h2>Connected components <span class="note">whole database · events and persons joined by roles (not officer), event links and associations; places do not join</span></h2>
          <p class="summary">
            {{ stats.components.nodes.toLocaleString('en') }} events and persons form
            <strong>{{ stats.components.count.toLocaleString('en') }}</strong> components. The largest has
            <strong>{{ stats.components.largest.toLocaleString('en') }}</strong> nodes
            ({{ percent(stats.components.largest, stats.components.nodes) }});
            {{ stats.components.isolated.toLocaleString('en') }} nodes are connected to nothing.
          </p>
          <table class="table narrow">
            <thead>
              <tr><th>Size (nodes)</th><th class="num">Components</th><th class="num">Nodes</th><th class="num">Share of nodes</th></tr>
            </thead>
            <tbody>
              <tr v-for="s in stats.components.sizes" :key="s.from">
                <td>{{ sizeLabel(s.from, s.to) }}</td>
                <td class="num">{{ s.components.toLocaleString('en') }}</td>
                <td class="num">{{ s.nodes.toLocaleString('en') }}</td>
                <td class="num">{{ percent(s.nodes, stats.components.nodes) }}</td>
              </tr>
            </tbody>
          </table>
        </section>
      </div>
    </template>
  </div>
</template>

<style scoped>
.stats-view {
  flex: 1;
  display: flex;
  flex-direction: column;
  padding: 20px 28px;
  overflow-y: auto;
  color: #e2e8f0;
}
.page-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
  margin-bottom: 16px;
}
.page-header h1 { font-size: 1.4rem; color: #f1f5f9; font-weight: 600; }
.period { display: flex; align-items: center; gap: 10px; font-size: 0.85rem; color: #94a3b8; }
.period label { display: flex; align-items: center; gap: 6px; }
.period input {
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 5px 8px;
  border-radius: 6px;
  font: inherit;
  color-scheme: dark;
}
.btn {
  padding: 6px 12px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.8rem;
  cursor: pointer;
}
.btn.primary { background: #6366f1; color: white; }
.btn.primary:hover:not(:disabled) { background: #4f46e5; }
.btn.ghost { background: #232735; color: #e2e8f0; border-color: #2d3148; }
.btn:disabled { opacity: 0.6; cursor: default; }
.status {
  padding: 10px 14px;
  border-radius: 6px;
  background: #1a1d27;
  border: 1px solid #2d3148;
  color: #cbd5e1;
  font-size: 0.9rem;
  margin-bottom: 12px;
}
.status.error { background: rgba(153, 27, 27, 0.25); border-color: #ef4444; color: #fecaca; }
.stale { opacity: 0.6; transition: opacity 0.2s; }
.tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 12px; margin-bottom: 16px; }
.tile { background: #1a1d27; border: 1px solid #2d3148; border-radius: 8px; padding: 12px 16px; }
.tile-value { font-size: 1.6rem; font-weight: 600; color: #f1f5f9; font-variant-numeric: tabular-nums; }
.tile-label { font-size: 0.78rem; color: #94a3b8; }
.grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 16px; }
.card { background: #1a1d27; border: 1px solid #2d3148; border-radius: 8px; padding: 14px 16px; display: flex; flex-direction: column; gap: 8px; }
.card.wide { grid-column: 1 / -1; }
.card h2 { margin: 0 0 4px; font-size: 0.85rem; color: #a5b4fc; text-transform: uppercase; letter-spacing: 0.05em; font-weight: 600; }
.note { text-transform: none; letter-spacing: 0; color: #64748b; font-weight: 400; margin-left: 6px; }
.muted { color: #94a3b8; font-style: italic; font-size: 0.85rem; }
.summary { margin: 0; font-size: 0.85rem; color: #cbd5e1; }
.hbar { display: grid; grid-template-columns: 150px 1fr 60px; align-items: center; gap: 10px; font-size: 0.82rem; }
.hbar-label { color: #cbd5e1; display: flex; align-items: center; gap: 6px; }
.hbar-track { height: 10px; }
.hbar-fill { display: block; height: 100%; background: #6366f1; border-radius: 0 4px 4px 0; min-width: 2px; }
.hbar:hover .hbar-fill { filter: brightness(1.25); }
.hbar-value { text-align: right; color: #e2e8f0; font-variant-numeric: tabular-nums; }
.dot { width: 9px; height: 9px; border-radius: 50%; display: inline-block; }
.table { width: 100%; border-collapse: collapse; font-size: 0.83rem; }
.table.narrow { width: auto; min-width: 420px; align-self: flex-start; }
.table th, .table td { text-align: left; padding: 7px 10px; border-bottom: 1px solid #2d3148; }
.table th { color: #a5b4fc; font-size: 0.72rem; text-transform: uppercase; letter-spacing: 0.05em; font-weight: 600; background: #232735; }
.table tbody tr:last-child td { border-bottom: none; }
.table tbody tr:hover { background: #232735; }
.num { text-align: right !important; font-variant-numeric: tabular-nums; }
.actions { text-align: right; white-space: nowrap; }
.link-btn { background: none; border: none; padding: 0 0 0 10px; color: #a5b4fc; font: inherit; cursor: pointer; text-decoration: none; }
.link-btn:hover { text-decoration: underline; }
@media (max-width: 900px) { .grid { grid-template-columns: 1fr; } }
</style>
