<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'

import GraphCanvas from '@/components/GraphCanvas.vue'
import GraphNodeCard from '@/components/GraphNodeCard.vue'
import { MAX_NODES, NEIGHBORHOOD_LIMIT, useGraphStore } from '@/stores/graph'
import { usePersonsStore } from '@/stores/persons'
import {
  edgeColors,
  edgeTypeLabels,
  edgeTypes,
  nodeColors,
  nodeTypeLabels,
  nodeTypes,
} from '@/composables/useGraphStyle'
import { severityColors, severityLabels } from '@/composables/useSeverity'
import type { GraphEdgeType, GraphNodeType, PersonDto } from '@/types/api'

/**
 * The Graph page. The URL says which node the graph is opened from and how deep
 * (`/graph?node=person:{id}&depth=2`), so a graph can be bookmarked or opened from
 * the map and the persons page; the store keeps what was expanded or collapsed
 * since, so coming back to the page shows the same picture.
 */

const DEPTHS = [1, 2, 3]

const route = useRoute()
const router = useRouter()
const graph = useGraphStore()
const personsStore = usePersonsStore()
const { nodeList, edgeList, hiddenNeighbours, centerId, truncated, loadError, actionError, path, isLoading } =
  storeToRefs(graph)

const canvas = ref<InstanceType<typeof GraphCanvas> | null>(null)
const selectedId = ref<string | null>(null)
const selectedNode = computed(() => (selectedId.value ? graph.nodes.get(selectedId.value) ?? null : null))
/** The node a path is being looked for from, while its other end is picked. */
const pathSource = ref<string | null>(null)
const pathSourceNode = computed(() => (pathSource.value ? graph.nodes.get(pathSource.value) ?? null : null))
const pathInput = ref<HTMLInputElement | null>(null)

// ── The URL ────────────────────────────────────────────────────────────────
const nodeParam = computed(() => (typeof route.query.node === 'string' ? route.query.node : null))

const depthParam = computed(() => {
  const depth = Number(route.query.depth)
  return DEPTHS.includes(depth) ? depth : 1
})

watch(
  [nodeParam, depthParam],
  ([node, depth]) => {
    if (!node) return
    // Coming back to the page: the store already shows this graph.
    const shown = graph.centerId === node && graph.depth === depth && graph.nodes.size > 0
    if (shown && !graph.loadError) return
    selectedId.value = null
    pathSource.value = null
    void graph.load(node, depth)
  },
  { immediate: true },
)

function changeDepth(event: Event): void {
  const depth = (event.target as HTMLSelectElement).value
  void router.replace({ query: { ...route.query, depth } })
}

// ── Selection ──────────────────────────────────────────────────────────────
// A collapse or a new graph may remove the selected node.
watch(nodeList, () => {
  if (selectedId.value && !graph.nodes.has(selectedId.value)) selectedId.value = null
  if (pathSource.value && !graph.nodes.has(pathSource.value)) cancelPath()
})

function onSelect(id: string | null): void {
  // While picking the end of a path, a click on a node ends it; the background does nothing.
  if (pathSource.value) {
    if (id && id !== pathSource.value) finishPath(id)
    return
  }
  selectedId.value = id
}

function expand(id: string): void {
  if ((hiddenNeighbours.value.get(id) ?? 0) > 0) void graph.expand(id)
}

function centerOn(id: string): void {
  void router.push({ name: 'graph', query: { node: id, depth: String(depthParam.value) } })
}

function onKeydown(event: KeyboardEvent): void {
  if (event.key !== 'Escape') return
  if (pathSource.value) cancelPath()
  else selectedId.value = null
}

onMounted(() => window.addEventListener('keydown', onKeydown))

// ── Filters ────────────────────────────────────────────────────────────────
const visibleNodeTypes = ref<GraphNodeType[]>([...nodeTypes])
const visibleEdgeTypes = ref<GraphEdgeType[]>([...edgeTypes])
const legendOpen = ref(true)

// ── Export ─────────────────────────────────────────────────────────────────
const exportError = ref<string | null>(null)

async function exportPng(): Promise<void> {
  exportError.value = null
  try {
    const blob = await canvas.value?.exportPng()
    if (!blob) return
    const stamp = new Date().toISOString().slice(0, 19).replace(/[-:]/g, '').replace('T', '-')
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = `graph-${stamp}.png`
    link.click()
    URL.revokeObjectURL(url)
  } catch {
    exportError.value = 'Could not export the graph.'
  }
}

// ── Path ───────────────────────────────────────────────────────────────────
const pathSummary = computed(() => {
  const ids = path.value?.nodeIds
  if (!ids?.length) return null
  const steps = ids.length - 1
  const label = (id: string) => graph.nodes.get(id)?.label ?? id
  return {
    steps: `${steps} step${steps === 1 ? '' : 's'}`,
    ends: `${label(ids[0]!)} → ${label(ids[ids.length - 1]!)}`,
  }
})

function startPath(): void {
  pathSource.value = selectedId.value
  clearSearch()
  void nextTick(() => pathInput.value?.focus())
}

function finishPath(to: string): void {
  const from = pathSource.value
  if (!from || to === from) return
  cancelPath()
  void graph.findPath(from, to)
}

function cancelPath(): void {
  pathSource.value = null
  clearSearch()
}

// ── Person search: the start of a graph (empty state) or the end of a path ─
const query = ref('')
const suggestions = ref<PersonDto[]>([])
let searchTimer: ReturnType<typeof setTimeout> | null = null

watch(query, (q) => {
  if (searchTimer) clearTimeout(searchTimer)
  if (!q.trim()) {
    suggestions.value = []
    return
  }
  searchTimer = setTimeout(async () => {
    try {
      suggestions.value = await personsStore.search(q.trim())
    } catch {
      suggestions.value = []
    }
  }, 200)
})

function clearSearch(): void {
  if (searchTimer) clearTimeout(searchTimer)
  query.value = ''
  suggestions.value = []
}

function pickPerson(p: PersonDto): void {
  const node = `person:${p.id}`
  if (pathSource.value) {
    finishPath(node)
    return
  }
  clearSearch()
  void router.push({ name: 'graph', query: { node, depth: '1' } })
}

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  if (searchTimer) clearTimeout(searchTimer)
})
</script>

<template>
  <div class="graph-view">
    <!-- No start node: pick one. -->
    <div v-if="!nodeParam" class="start">
      <h1>Graph</h1>
      <p class="muted">Start from a person, or open the graph from an event on the map or from the persons page.</p>
      <input v-model="query" type="search" placeholder="Search person by name…" autocomplete="off" aria-label="Person" />
      <ul v-if="suggestions.length" class="suggestions">
        <li v-for="s in suggestions" :key="s.id">
          <button type="button" class="suggestion" @click="pickPerson(s)">
            {{ s.firstName }} {{ s.lastName }}
            <span v-if="s.citizenships.length" class="hint">{{ s.citizenships.join(', ') }}</span>
          </button>
        </li>
      </ul>
    </div>

    <template v-else>
      <div class="graph-main">
        <div class="toolbar">
          <label class="field">
            Depth
            <select :value="depthParam" aria-label="Depth" @change="changeDepth">
              <option v-for="d in DEPTHS" :key="d" :value="d">{{ d }}</option>
            </select>
          </label>

          <fieldset class="filter">
            <legend class="sr-only">Node types</legend>
            <label v-for="t in nodeTypes" :key="t" class="check">
              <input v-model="visibleNodeTypes" type="checkbox" :value="t" />
              {{ nodeTypeLabels[t] }}
            </label>
          </fieldset>

          <fieldset class="filter">
            <legend class="sr-only">Edge types</legend>
            <label v-for="t in edgeTypes" :key="t" class="check">
              <input v-model="visibleEdgeTypes" type="checkbox" :value="t" />
              {{ edgeTypeLabels[t] }}
            </label>
          </fieldset>

          <label class="check" title="Available after the ML module">
            <input type="checkbox" disabled />
            Predicted links
          </label>

          <span class="spacer" />
          <span class="count">{{ nodeList.length }} nodes · {{ edgeList.length }} edges</span>
          <button class="btn ghost small" :disabled="!nodeList.length" @click="canvas?.fit()">Fit</button>
          <button class="btn ghost small" :disabled="!nodeList.length" @click="canvas?.relayout()">Re-layout</button>
          <button class="btn ghost small" :disabled="!nodeList.length" @click="exportPng">Export PNG</button>
        </div>

        <div class="canvas-wrap">
          <GraphCanvas
            ref="canvas"
            :nodes="nodeList"
            :edges="edgeList"
            :hidden-neighbours="hiddenNeighbours"
            :center-id="centerId"
            :selected-id="selectedId"
            :visible-node-types="visibleNodeTypes"
            :visible-edge-types="visibleEdgeTypes"
            :path="path"
            :picking="pathSource !== null"
            @select="onSelect"
            @expand="expand"
          />

          <div class="banners">
            <div v-if="pathSourceNode" class="banner path-bar">
              <span>
                Path from <strong>{{ pathSourceNode.label }}</strong> to: click a node, or
              </span>
              <div class="path-search">
                <input
                  ref="pathInput"
                  v-model="query"
                  type="search"
                  placeholder="search a person…"
                  autocomplete="off"
                  aria-label="End of the path"
                />
                <ul v-if="suggestions.length" class="suggestions">
                  <li v-for="s in suggestions" :key="s.id">
                    <button type="button" class="suggestion" @click="pickPerson(s)">
                      {{ s.firstName }} {{ s.lastName }}
                      <span v-if="s.citizenships.length" class="hint">{{ s.citizenships.join(', ') }}</span>
                    </button>
                  </li>
                </ul>
              </div>
              <button class="btn ghost small" title="Esc" @click="cancelPath">Cancel</button>
            </div>
            <div v-else-if="pathSummary" class="banner path-bar">
              <span>
                <strong>Path: {{ pathSummary.steps }}</strong> · {{ pathSummary.ends }}
              </span>
              <button class="btn ghost small" @click="graph.clearPath()">Clear path</button>
            </div>
            <div v-if="truncated" class="banner">
              The graph was cut to {{ NEIGHBORHOOD_LIMIT }} nodes. Increase depth carefully or start from a
              more specific node.
            </div>
            <div v-if="actionError" class="banner error">
              {{ actionError }}
              <button class="icon-btn" aria-label="Dismiss" @click="actionError = null">✕</button>
            </div>
            <div v-if="exportError" class="banner error">
              {{ exportError }}
              <button class="icon-btn" aria-label="Dismiss" @click="exportError = null">✕</button>
            </div>
          </div>

          <div v-if="isLoading" class="loading">Loading…</div>
          <div v-if="loadError && !isLoading" class="state error">
            <p>Could not load the graph: {{ loadError }}</p>
            <RouterLink :to="{ name: 'graph' }" class="btn ghost small">Start over</RouterLink>
          </div>

          <div class="legend">
            <button class="legend-toggle" :aria-expanded="legendOpen" @click="legendOpen = !legendOpen">
              Legend {{ legendOpen ? '▾' : '▸' }}
            </button>
            <template v-if="legendOpen">
            <div class="legend-row">
              <span class="shape rect" :style="{ background: severityColors[3] }" /> Event
              <span class="severity-scale">
                <span
                  v-for="(color, level) in severityColors"
                  :key="level"
                  class="dot"
                  :style="{ background: color }"
                  :title="severityLabels[level]"
                />
              </span>
            </div>
            <div class="legend-row"><span class="shape circle" :style="{ background: nodeColors.person }" /> Person</div>
            <div class="legend-row">
              <span class="shape diamond" :style="{ background: nodeColors.location }" /> Place (events there)
            </div>
            <div v-for="t in edgeTypes" :key="t" class="legend-row">
              <span class="line" :style="{ background: edgeColors[t] }" /> {{ edgeTypeLabels[t] }}
            </div>
            <div class="legend-row muted"><span class="badge">+N</span> neighbours not shown</div>
            <div class="legend-hint muted">Double-click a node to expand it. Up to {{ MAX_NODES }} nodes.</div>
            </template>
          </div>
        </div>
      </div>

      <GraphNodeCard
        v-if="selectedNode"
        :node="selectedNode"
        :hidden="hiddenNeighbours.get(selectedNode.id) ?? 0"
        :is-center="selectedNode.id === centerId"
        :has-room="nodeList.length < MAX_NODES"
        :can-collapse="graph.leavesOf(selectedNode.id).length > 0"
        :is-loading="isLoading"
        :is-picking-path="pathSource === selectedNode.id"
        @expand="expand(selectedNode.id)"
        @collapse="graph.collapse(selectedNode.id)"
        @center="centerOn(selectedNode.id)"
        @find-path="startPath"
        @close="selectedId = null"
      />
    </template>
  </div>
</template>

<style scoped>
.graph-view {
  flex: 1;
  display: flex;
  min-width: 0;
  color: #e2e8f0;
  background: #0f1117;
}

/* ── Empty state ── */
.start {
  margin: 80px auto 0;
  width: 420px;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.start h1 { font-size: 1.4rem; color: #f1f5f9; font-weight: 600; }

input[type='search'],
select {
  background: #0f1117;
  border: 1px solid #2d3148;
  border-radius: 6px;
  color: #e2e8f0;
  padding: 6px 10px;
  font: inherit;
  font-size: 0.85rem;
}

input[type='search']:focus,
select:focus {
  outline: none;
  border-color: #6366f1;
}

.suggestions {
  list-style: none;
  margin: 0;
  padding: 4px 0;
  background: #232735;
  border: 1px solid #2d3148;
  border-radius: 6px;
  max-height: 240px;
  overflow-y: auto;
}

.suggestion {
  display: block;
  width: 100%;
  text-align: left;
  background: none;
  border: none;
  color: #e2e8f0;
  padding: 6px 10px;
  font: inherit;
  font-size: 0.85rem;
  cursor: pointer;
}

.suggestion:hover { background: #2d3148; }
.hint { color: #94a3b8; font-size: 0.75rem; margin-left: 4px; }
.muted { color: #94a3b8; }

/* ── Toolbar ── */
.graph-main {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 16px;
  padding: 8px 14px;
  background: #1a1d27;
  border-bottom: 1px solid #2d3148;
  font-size: 0.8rem;
}

.field { display: flex; align-items: center; gap: 6px; color: #94a3b8; }
.filter { display: flex; gap: 10px; border: none; margin: 0; padding: 0; }
.check { display: flex; align-items: center; gap: 4px; cursor: pointer; }
.check:has(input:disabled) { color: #64748b; cursor: not-allowed; }
.spacer { flex: 1; }
.count { color: #94a3b8; }

.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
}

/* ── Canvas and overlays ── */
.canvas-wrap {
  position: relative;
  flex: 1;
  min-height: 0;
}

.banners {
  position: absolute;
  top: 10px;
  left: 50%;
  transform: translateX(-50%);
  display: flex;
  flex-direction: column;
  gap: 6px;
  z-index: 20;
  max-width: 640px;
}

.banner {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 10px;
  background: rgba(30, 41, 59, 0.95);
  border: 1px solid #334155;
  border-radius: 6px;
  font-size: 0.8rem;
}

.path-bar { border-color: #6366f1; }
.path-bar strong { color: #c7d2fe; font-weight: 600; }

.path-search {
  position: relative;
  width: 220px;
}

.path-search input { width: 100%; }

.path-search .suggestions {
  position: absolute;
  top: calc(100% + 4px);
  left: 0;
  right: 0;
  z-index: 30;
}

.banner.error {
  background: rgba(127, 29, 29, 0.9);
  border-color: #b91c1c;
  color: #fecaca;
}

.loading {
  position: absolute;
  top: 10px;
  right: 14px;
  z-index: 20;
  padding: 4px 10px;
  background: #1a1d27;
  border: 1px solid #2d3148;
  border-radius: 6px;
  font-size: 0.8rem;
  color: #a5b4fc;
}

.state {
  position: absolute;
  inset: 0;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
  z-index: 15;
}

.state.error p { color: #fca5a5; }

.legend {
  position: absolute;
  left: 12px;
  bottom: 12px;
  z-index: 10;
  padding: 8px 10px;
  background: rgba(26, 29, 39, 0.92);
  border: 1px solid #2d3148;
  border-radius: 6px;
  font-size: 0.75rem;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.legend-toggle {
  align-self: flex-start;
  background: none;
  border: none;
  padding: 0;
  color: #a5b4fc;
  font: inherit;
  font-weight: 600;
  cursor: pointer;
}

.legend-row { display: flex; align-items: center; gap: 6px; }
.legend-hint { margin-top: 2px; }

.shape { display: inline-block; width: 12px; height: 12px; flex-shrink: 0; }
.shape.rect { width: 16px; height: 10px; border-radius: 3px; }
.shape.circle { border-radius: 50%; }
.shape.diamond { width: 9px; height: 9px; transform: rotate(45deg); margin: 0 2px; }
.severity-scale { display: inline-flex; gap: 2px; margin-left: 4px; }
.dot { width: 7px; height: 7px; border-radius: 50%; }
.line { display: inline-block; width: 16px; height: 3px; border-radius: 2px; flex-shrink: 0; }

.badge {
  padding: 0 5px;
  border-radius: 999px;
  background: #6366f1;
  color: #fff;
  font-size: 0.65rem;
  font-weight: 600;
}

.btn {
  padding: 6px 12px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.8rem;
  cursor: pointer;
  text-decoration: none;
}

.btn.small { padding: 4px 10px; }
.btn.ghost { background: #232735; color: #e2e8f0; border-color: #2d3148; }
.btn.ghost:hover:not(:disabled) { background: #2d3148; }
.btn:disabled { opacity: 0.55; cursor: not-allowed; }

.icon-btn {
  background: transparent;
  border: none;
  color: inherit;
  cursor: pointer;
  padding: 0 4px;
  border-radius: 4px;
}

.icon-btn:hover { background: rgba(255, 255, 255, 0.1); }
</style>
