<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import 'leaflet.markercluster'
import 'leaflet.markercluster/dist/MarkerCluster.css'
import 'leaflet.markercluster/dist/MarkerCluster.Default.css'
import { storeToRefs } from 'pinia'

import { useAuthStore } from '@/stores/auth'
import { useEventsStore } from '@/stores/events'
import { usePersonsStore } from '@/stores/persons'
import { useUiStore } from '@/stores/ui'
import { formatApiError } from '@/services/apiError'
import { colorForSeverity, labelForSeverity } from '@/composables/useSeverity'
import { eventTypes, labelForEventType } from '@/composables/useEventType'
import type { EventType, MapPointDto } from '@/types/api'
import NewEventDialog from '@/components/NewEventDialog.vue'
import EventDetailPanel from '@/components/EventDetailPanel.vue'

/**
 * Full-viewport Leaflet map. Displays every geolocated crime event (light
 * points from GET /api/events/map-points, not a page of full events) as a
 * severity-coloured circle marker inside a marker-cluster group so the
 * viewport stays legible even in dense areas. Hover shows a compact
 * tooltip (title + address + type + severity); click loads the event detail into
 * the side panel via <c>eventsStore.select()</c>.
 *
 * A period and a type filter (top right) narrow the markers on the client. The types are
 * remembered in localStorage; the period only until the page is reloaded, so that events
 * are never missing because of a period chosen days ago.
 *
 * When the user hits "New Event" in the navbar the UI store flips into
 * <c>isPickingLocation</c> mode: the map swaps its cursor + click handler
 * to capture a lat/lng pair and hands it off to <see cref="NewEventDialog"/>.
 *
 * `?event={id}` (e.g. Open on the Graph page) zooms in until the event's
 * marker leaves its cluster and then selects the event.
 *
 * The centre and zoom are kept in the UI store, so coming back to the map shows
 * the same place; `?event=` wins over the remembered view.
 */

const route = useRoute()
const router = useRouter()
const authStore = useAuthStore()
const eventsStore = useEventsStore()
const personsStore = usePersonsStore()
const uiStore = useUiStore()
const { points, truncated, isLoading, error, selected } = storeToRefs(eventsStore)
const { isPickingLocation, caseOnMap, mapFrom, mapTo } = storeToRefs(uiStore)

const mapContainer = ref<HTMLDivElement | null>(null)
let map: L.Map | null = null
let clusterGroup: L.MarkerClusterGroup | null = null
/** Rings around the events of the case shown from Case analysis (above the clusters' places). */
let caseLayer: L.LayerGroup | null = null

const DEFAULT_CENTER: L.LatLngExpression = [50.0755, 14.4378] // Prague
const DEFAULT_ZOOM = 5
/** Street level: an opened event is shown at least this close. */
const EVENT_ZOOM = 16
/** Leaflet does not promise to call back (e.g. a move is interrupted), so waits are capped. */
const REVEAL_TIMEOUT_MS = 3000
const MARKERS_READY_TIMEOUT_MS = 5000

// ── Type filter ─────────────────────────────────────────────────
const TYPE_FILTER_KEY = 'fg.map.eventTypes'

/** Selected types; empty means "All". */
const activeTypes = ref<EventType[]>(loadTypeFilter())

function loadTypeFilter(): EventType[] {
  try {
    const raw = JSON.parse(localStorage.getItem(TYPE_FILTER_KEY) ?? '[]') as unknown
    return Array.isArray(raw) ? eventTypes.filter((t) => raw.includes(t)) : []
  } catch {
    return []
  }
}

watch(activeTypes, (types) => {
  try {
    localStorage.setItem(TYPE_FILTER_KEY, JSON.stringify(types))
  } catch {
    // Storage may be unavailable (private mode, quota); the filter still works.
  }
})

function toggleType(type: EventType) {
  const next = activeTypes.value.includes(type)
    ? activeTypes.value.filter((t) => t !== type)
    : [...activeTypes.value, type]
  // Every type selected is the same as no filter.
  activeTypes.value = next.length === eventTypes.length ? [] : next
}

// ── Period filter ───────────────────────────────────────────────
/** Midnight of a local day `yyyy-MM-dd`, moved by `addDays`; null when no day is chosen. */
function localMidnight(day: string, addDays = 0): number | null {
  const [y, m, d] = day.split('-').map(Number)
  return y && m && d ? new Date(y, m - 1, d + addDays).getTime() : null
}

const isPeriodReversed = computed(() => !!mapFrom.value && !!mapTo.value && mapFrom.value > mapTo.value)

/** Events of the chosen period; the days are local, like the times shown in the panel. */
const periodEvents = computed(() => {
  const from = localMidnight(mapFrom.value)
  const to = localMidnight(mapTo.value, 1)
  if (from === null && to === null) return points.value
  return points.value.filter((e) => {
    const at = Date.parse(e.occurredAt)
    return (from === null || at >= from) && (to === null || at < to)
  })
})

function clearPeriod() {
  mapFrom.value = ''
  mapTo.value = ''
}

const typeCounts = computed(() => {
  const counts = new Map<EventType, number>()
  for (const e of periodEvents.value) {
    counts.set(e.eventType, (counts.get(e.eventType) ?? 0) + 1)
  }
  return counts
})

const visibleEvents = computed(() =>
  activeTypes.value.length
    ? periodEvents.value.filter((e) => activeTypes.value.includes(e.eventType))
    : periodEvents.value,
)

const canvasClass = computed(() => ({
  'map-canvas': true,
  'picking-mode': isPickingLocation.value,
}))

function buildMarker(event: MapPointDto): L.CircleMarker {
  const marker = L.circleMarker([event.latitude, event.longitude], {
    radius: 9,
    color: '#0f172a',
    weight: 1.5,
    fillColor: colorForSeverity(event.severity),
    fillOpacity: 0.9,
  })

  const tooltipHtml = `
    <div class="marker-tooltip">
      <div class="tt-title">${escapeHtml(event.title)}</div>
      ${event.address ? `<div class="tt-address">${escapeHtml(event.address)}</div>` : ''}
      <div class="tt-severity">${escapeHtml(labelForEventType(event.eventType))} · ${escapeHtml(labelForSeverity(event.severity))}</div>
    </div>
  `
  marker.bindTooltip(tooltipHtml, {
    direction: 'top',
    offset: [0, -8],
    opacity: 0.95,
    className: 'crime-tooltip',
  })

  marker.on('click', () => {
    void eventsStore.select(event.id)
  })

  return marker
}

function escapeHtml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}

const markersById = new Map<string, L.CircleMarker>()

/**
 * Resolves when the cluster group has taken in the current markers: with chunked
 * loading that happens over several frames, and zoomToShowLayer fails on a marker
 * that has not been clustered yet. Never waits longer than MARKERS_READY_TIMEOUT_MS.
 */
let markersReady: Promise<void> = Promise.resolve()
let finishMarkers: (() => void) | null = null

function refreshMarkers() {
  if (!clusterGroup) return
  finishMarkers?.()
  finishMarkers = null
  markersById.clear()
  clusterGroup.clearLayers()

  const events = visibleEvents.value
  if (!events.length) {
    markersReady = Promise.resolve()
    return
  }
  markersReady = new Promise<void>((resolve) => {
    const finish = () => {
      window.clearTimeout(timer)
      resolve()
    }
    const timer = window.setTimeout(finish, MARKERS_READY_TIMEOUT_MS)
    finishMarkers = finish
  })
  const markers = events.map((event) => {
    const marker = buildMarker(event)
    markersById.set(event.id, marker)
    return marker
  })
  // One bulk add: clusters are computed once, not after every marker.
  clusterGroup.addLayers(markers)
}

/** Starts a Leaflet action that reports back through `done`, giving up after `ms`. */
function within(ms: number, start: (done: () => void) => void): Promise<void> {
  return new Promise((resolve) => {
    const timer = window.setTimeout(resolve, ms)
    start(() => {
      window.clearTimeout(timer)
      resolve()
    })
  })
}

let revealSeq = 0

/**
 * Brings the event into view: zooms in until its marker leaves the cluster (or
 * spiderfies a pile of events at one spot), then at least to street level. An
 * event without a marker (filtered out, or not among the map points) is flown
 * to by its coordinates, when they are known.
 */
async function revealEvent(id: string, point: L.LatLngExpression | null): Promise<void> {
  const seq = ++revealSeq
  await markersReady
  const group = clusterGroup
  if (seq !== revealSeq || !map || !group) return

  const marker = markersById.get(id)
  if (marker && group.hasLayer(marker)) {
    await within(REVEAL_TIMEOUT_MS, (done) => group.zoomToShowLayer(marker, done))
    const current = map
    // In a sparse area the marker leaves its cluster while the whole region is still in view.
    if (seq !== revealSeq || !current || !current.hasLayer(marker) || current.getZoom() >= EVENT_ZOOM) return
    await within(REVEAL_TIMEOUT_MS, (done) => {
      current.once('moveend', done)
      current.flyTo(marker.getLatLng(), EVENT_ZOOM, { duration: 0.6 })
    })
  } else if (point) {
    map.flyTo(point, Math.max(map.getZoom(), EVENT_ZOOM), { duration: 0.6 })
  }
}

function rememberView() {
  // After sign-out the map is still torn down and must not store the view again.
  if (!map || !authStore.isAuthenticated) return
  const center = map.getCenter()
  uiStore.saveMapView({ lat: center.lat, lng: center.lng, zoom: map.getZoom() })
}

function handleMapClick(e: L.LeafletMouseEvent) {
  if (!isPickingLocation.value) return
  uiStore.locationPicked(e.latlng.lat, e.latlng.lng)
}

function handleEscape(e: KeyboardEvent) {
  if (e.key === 'Escape' && isPickingLocation.value) {
    uiStore.cancelPicking()
  }
}

/** The event in `?event=` could not be opened. */
const openError = ref<string | null>(null)

/** Markers of the first load are on the map. */
let initialLoad: Promise<void> = Promise.resolve()

/**
 * Zooms to the event in `?event=`, then selects it, and drops the parameter so it
 * is not applied again.
 */
async function openEventFromQuery(): Promise<void> {
  const id = route.query.event
  if (typeof id !== 'string') return
  void router.replace({ query: { ...route.query, event: undefined } })
  openError.value = null
  try {
    await initialLoad
    await revealEvent(id, null)
    await eventsStore.select(id)
  } catch (err) {
    openError.value = formatApiError(err)
  }
}

watch(() => route.query.event, () => void openEventFromQuery())

onMounted(async () => {
  if (!mapContainer.value) return

  const saved = uiStore.mapView
  map = L.map(mapContainer.value, {
    center: saved ? [saved.lat, saved.lng] : DEFAULT_CENTER,
    zoom: saved?.zoom ?? DEFAULT_ZOOM,
    worldCopyJump: true,
  })

  L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
    maxZoom: 19,
    attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
  }).addTo(map)

  clusterGroup = L.markerClusterGroup({
    showCoverageOnHover: false,
    maxClusterRadius: 60,
    // Tens of thousands of markers are added in chunks so the page stays responsive.
    chunkedLoading: true,
    chunkProgress: (processed, total) => {
      if (processed >= total) finishMarkers?.()
    },
  })
  map.addLayer(clusterGroup)

  map.on('click', handleMapClick)
  map.on('moveend', rememberView)
  window.addEventListener('keydown', handleEscape)

  initialLoad = (async () => {
    try {
      await Promise.all([
        eventsStore.fetchMapPoints(),
        personsStore.fetchAll(),
      ])
    } catch {
      // error state is surfaced via the store; the map stays usable.
    }
    refreshMarkers()
    await markersReady
  })()
  void openEventFromQuery()
  drawCase()
  await initialLoad
})

watch(visibleEvents, () => {
  refreshMarkers()
})

/** Marks the events of `caseOnMap` with rings and fits the map to them; removes the marks when it is cleared. */
function drawCase(): void {
  if (!map) return
  caseLayer?.remove()
  caseLayer = null
  const c = caseOnMap.value
  if (!c || !c.points.length) return
  caseLayer = L.layerGroup(
    c.points.map((p) =>
      L.circleMarker([p.lat, p.lng], { radius: 15, color: '#a5b4fc', weight: 3, fill: false })
        .bindTooltip(escapeHtml(p.title), { direction: 'top', offset: [0, -12], className: 'crime-tooltip' })
        .on('click', () => void eventsStore.select(p.id)),
    ),
  ).addTo(map)
  map.fitBounds(L.latLngBounds(c.points.map((p) => [p.lat, p.lng] as L.LatLngTuple)), {
    padding: [80, 80],
    maxZoom: 15,
  })
}

watch(caseOnMap, drawCase)

// When an event is selected (a marker click, a new event, or one opened by a link), bring it into view.
watch(selected, (event) => {
  if (event) openError.value = null
  if (event && typeof event.latitude === 'number' && typeof event.longitude === 'number') {
    void revealEvent(event.id, [event.latitude, event.longitude])
  }
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleEscape)
  finishMarkers?.()
  map?.remove()
  map = null
  clusterGroup = null
  caseLayer = null
  markersById.clear()
})
</script>

<template>
  <div class="map-view">
    <div ref="mapContainer" :class="canvasClass" />

    <div v-if="isPickingLocation" class="map-status picking">
      🎯 Click on the map to place the new event —
      <button class="cancel-link" @click="uiStore.cancelPicking()">cancel</button>
    </div>
    <div v-else-if="isLoading" class="map-status loading">Loading events…</div>
    <div v-else-if="error" class="map-status error">
      Could not load events: {{ error }}
    </div>
    <div v-else-if="openError" class="map-status error">
      Could not open the event: {{ openError }}
    </div>
    <div v-else-if="truncated" class="map-status warning">
      Only the newest {{ points.length.toLocaleString('en') }} events are shown on the map.
    </div>

    <div v-if="caseOnMap" class="case-banner">
      Case: {{ caseOnMap.points.length }} events marked with rings
      <button class="cancel-link" @click="uiStore.clearCaseOnMap()">clear</button>
    </div>

    <div class="type-filter" role="group" aria-label="Filter events by period and type">
      <div class="legend-title period-title">
        Period
        <button v-if="mapFrom || mapTo" class="clear-link" @click="clearPeriod">All time</button>
      </div>
      <div class="period">
        <label>From <input v-model.lazy="mapFrom" type="date" /></label>
        <label>To <input v-model.lazy="mapTo" type="date" /></label>
      </div>
      <div v-if="isPeriodReversed" class="period-error">The period ends before it starts.</div>
      <div class="legend-title">Event type</div>
      <div class="type-chips">
        <button
          class="type-chip"
          :class="{ active: !activeTypes.length }"
          :aria-pressed="!activeTypes.length"
          @click="activeTypes = []"
        >All</button>
        <button
          v-for="type in eventTypes"
          :key="type"
          class="type-chip"
          :class="{ active: activeTypes.includes(type) }"
          :aria-pressed="activeTypes.includes(type)"
          @click="toggleType(type)"
        >
          {{ labelForEventType(type) }}
          <span class="type-count">{{ typeCounts.get(type) ?? 0 }}</span>
        </button>
      </div>
      <div class="type-summary">
        Showing {{ visibleEvents.length }} of {{ points.length }} events
      </div>
    </div>

    <div class="severity-legend">
      <div class="legend-title">Severity</div>
      <div v-for="level in [1, 2, 3, 4, 5]" :key="level" class="legend-row">
        <span class="dot" :style="{ background: colorForSeverity(level) }" />
        <span class="lbl">{{ level }} — {{ labelForSeverity(level) }}</span>
      </div>
    </div>

    <EventDetailPanel />
    <NewEventDialog />
  </div>
</template>

<style scoped>
.map-view {
  position: relative;
  flex: 1;
  height: 100%;
  width: 100%;
  display: flex;
}

.map-canvas {
  position: absolute;
  inset: 0;
  z-index: 0;
}

.map-canvas.picking-mode {
  cursor: crosshair;
}

.map-canvas.picking-mode :deep(.leaflet-grab),
.map-canvas.picking-mode :deep(.leaflet-container) {
  cursor: crosshair !important;
}

.map-status {
  position: absolute;
  top: 12px;
  left: 50%;
  transform: translateX(-50%);
  padding: 8px 14px;
  border-radius: 8px;
  font-size: 0.85rem;
  z-index: 500;
  background: rgba(15, 17, 23, 0.85);
  color: #e2e8f0;
  border: 1px solid #2d3148;
}

.map-status.picking {
  background: rgba(99, 102, 241, 0.85);
  border-color: #a5b4fc;
  color: #f1f5f9;
}

.map-status.warning {
  background: rgba(146, 64, 14, 0.85);
  border-color: #f59e0b;
}

.map-status.error {
  background: rgba(153, 27, 27, 0.85);
  border-color: #ef4444;
}

.cancel-link {
  background: transparent;
  border: none;
  color: white;
  text-decoration: underline;
  cursor: pointer;
  font: inherit;
  padding: 0;
  margin-left: 6px;
}

.case-banner {
  position: absolute;
  bottom: 20px;
  left: 20px;
  padding: 8px 12px;
  background: rgba(15, 17, 23, 0.9);
  border: 1px solid #a5b4fc;
  border-radius: 8px;
  font-size: 0.8rem;
  color: #e2e8f0;
  z-index: 500;
}

.severity-legend {
  position: absolute;
  bottom: 20px;
  right: 20px;
  padding: 10px 14px;
  background: rgba(15, 17, 23, 0.9);
  border: 1px solid #2d3148;
  border-radius: 8px;
  font-size: 0.8rem;
  color: #e2e8f0;
  z-index: 500;
  min-width: 150px;
}

.type-filter {
  position: absolute;
  top: 12px;
  right: 12px;
  max-width: 300px;
  padding: 10px 12px;
  background: rgba(15, 17, 23, 0.9);
  border: 1px solid #2d3148;
  border-radius: 8px;
  font-size: 0.8rem;
  color: #e2e8f0;
  z-index: 500;
}

.period-title {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
}

.clear-link {
  border: none;
  background: none;
  padding: 0;
  color: #cbd5e1;
  font: inherit;
  font-weight: 400;
  font-size: 0.75rem;
  text-decoration: underline;
  cursor: pointer;
}

.period {
  display: flex;
  gap: 8px;
  margin-bottom: 10px;
}

.period label {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 2px;
  color: #94a3b8;
  font-size: 0.75rem;
}

.period input {
  width: 100%;
  padding: 3px 6px;
  border: 1px solid #2d3148;
  border-radius: 6px;
  background: #1a1d27;
  color: #e2e8f0;
  color-scheme: dark;
  font: inherit;
}

.period-error {
  margin: -4px 0 8px;
  color: #fca5a5;
}

.type-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}

.type-chip {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 3px 9px;
  border-radius: 12px;
  border: 1px solid #2d3148;
  background: #1a1d27;
  color: #cbd5e1;
  font: inherit;
  font-size: 0.75rem;
  cursor: pointer;
}

.type-chip:hover { border-color: #6366f1; }

.type-chip.active {
  background: #312e81;
  border-color: #6366f1;
  color: #e0e7ff;
}

.type-count {
  color: #94a3b8;
  font-size: 0.7rem;
}

.type-chip.active .type-count { color: #c7d2fe; }

.type-summary {
  margin-top: 8px;
  color: #94a3b8;
}

.legend-title {
  font-weight: 600;
  margin-bottom: 6px;
  color: #a5b4fc;
  letter-spacing: 0.03em;
}

.legend-row {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 2px 0;
}

.legend-row .dot {
  width: 12px;
  height: 12px;
  border-radius: 50%;
  border: 1px solid #0f172a;
  flex-shrink: 0;
}
</style>

<style>
/* Global overrides for the tooltip HTML — must be un-scoped because
   Leaflet renders the tooltip outside the component's DOM tree. */
.crime-tooltip {
  background: #1a1d27 !important;
  color: #e2e8f0 !important;
  border: 1px solid #2d3148 !important;
  padding: 8px 10px !important;
  border-radius: 6px !important;
  box-shadow: 0 4px 14px rgba(0, 0, 0, 0.4) !important;
  font-family: 'Segoe UI', system-ui, sans-serif;
  max-width: 240px;
}

.crime-tooltip::before {
  border-top-color: #1a1d27 !important;
}

.marker-tooltip .tt-title {
  font-weight: 600;
  margin-bottom: 4px;
  color: #f1f5f9;
}

.marker-tooltip .tt-address {
  font-size: 0.8rem;
  color: #94a3b8;
  margin-bottom: 4px;
}

.marker-tooltip .tt-severity {
  font-size: 0.75rem;
  color: #a5b4fc;
  text-transform: uppercase;
  letter-spacing: 0.05em;
}
</style>
