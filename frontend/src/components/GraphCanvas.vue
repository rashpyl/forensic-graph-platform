<script setup lang="ts">
import cytoscape, {
  type BaseLayoutOptions,
  type Core,
  type ElementDefinition,
  type Layouts,
  type StylesheetJson,
} from 'cytoscape'
import fcose from 'cytoscape-fcose'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'

import { colorForSeverity } from '@/composables/useSeverity'
import { edgeColors, edgeTypeLabels, graphBackground, nodeColors, predictedColor } from '@/composables/useGraphStyle'
import { labelForAssociationType, labelForConfidence } from '@/composables/useAssociationType'
import { labelForEventRole } from '@/composables/useEventRole'
import type { GraphPath } from '@/stores/graph'
import SuggestionExplanation from './SuggestionExplanation.vue'
import EventSuggestionReasons from './EventSuggestionReasons.vue'
import ForecastDetails from './ForecastDetails.vue'
import { labelForEventType } from '@/composables/useEventType'
import { percent } from '@/composables/useForecast'
import type {
  CaseForecastDto,
  ForecastRunDto,
  GraphEdgeDto,
  GraphEdgeType,
  GraphNodeDto,
  GraphNodeType,
  LinkSuggestionDto,
  PredictedEventLinkDto,
} from '@/types/api'

/**
 * A suggested link drawn as a dashed line: between two persons (Adamic–Adar, `person`)
 * or between two events (the event-link model, `event`).
 */
export interface PredictedEdge {
  id: string
  source: string
  target: string
  person?: LinkSuggestionDto
  event?: PredictedEventLinkDto
}

/**
 * The possible next event of a case, drawn as a dashed, unfilled node joined by a dashed line
 * to `anchor`, the latest event of the case on screen.
 */
export interface FutureEvent {
  id: string
  anchor: string
  forecast: CaseForecastDto
  run: ForecastRunDto
}

/**
 * Draws the graph with Cytoscape and the fCoSE layout. The parent owns the data
 * (the graph store); this component only mirrors it: new nodes appear next to a
 * neighbour already on screen and the layout runs again, removed ones disappear,
 * and nothing moves when only labels or badges change. Predicted links are drawn
 * dashed and take no part in the layout, so switching them on moves nothing. The same
 * holds for possible next events: each is placed in the free space next to its anchor.
 */

cytoscape.use(fcose)

const props = defineProps<{
  nodes: GraphNodeDto[]
  edges: GraphEdgeDto[]
  hiddenNeighbours: Map<string, number>
  centerId: string | null
  selectedId: string | null
  visibleNodeTypes: GraphNodeType[]
  visibleEdgeTypes: GraphEdgeType[]
  /** Highlighted, with everything else dimmed. */
  path: GraphPath | null
  /** The line and the neighbour picked in the node card's connections. */
  highlightedEdgeId: string | null
  highlightedNodeId: string | null
  /** Picking the end of a path: the cursor becomes a crosshair. */
  picking: boolean
  /** Suggested associations to draw; empty when the "Predicted links" switch is off. */
  predictedEdges: PredictedEdge[]
  /** Possible next events to draw; empty when the "Possible next events" switch is off. */
  futureEvents: FutureEvent[]
}>()

const emit = defineEmits<{
  /** A node was clicked, or the background (null). */
  select: [nodeId: string | null]
  /** A node was double-clicked. */
  expand: [nodeId: string]
}>()

/** Above this many nodes the layout jumps to its result instead of animating. */
const ANIMATION_LIMIT = 200
const LABEL_LENGTH = 30

interface FcoseOptions extends BaseLayoutOptions {
  name: 'fcose'
  quality: 'default' | 'proof'
  randomize: boolean
  animate: boolean
  animationDuration: number
  fit: boolean
  padding: number
  nodeDimensionsIncludeLabels: boolean
  idealEdgeLength: number
  nodeRepulsion: number
}

const container = ref<HTMLDivElement | null>(null)
let cy: Core | null = null
let layout: Layouts | null = null
let resizeObserver: ResizeObserver | null = null

// ── Labels and badges ──────────────────────────────────────────────────────
function shorten(text: string): string {
  return text.length > LABEL_LENGTH ? `${text.slice(0, LABEL_LENGTH - 1)}…` : text
}

function nodeLabel(n: GraphNodeDto): string {
  if (n.type !== 'location') return shorten(n.label)
  // The street part of the address; the city is the same for most places nearby.
  const street = n.address ? n.address.split(',')[0]!.trim() : n.label
  return `${shorten(street)} (${n.eventCount ?? 0})`
}

const badgeCache = new Map<string, string>()

/** "+N" in a pill, as an SVG data URI drawn over the node's top-right corner. */
function badge(hidden: number): string {
  const text = hidden > 99 ? '99+' : `+${hidden}`
  let uri = badgeCache.get(text)
  if (!uri) {
    const width = 8 + text.length * 7
    const svg =
      `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="16">` +
      `<rect width="${width}" height="16" rx="8" fill="#6366f1"/>` +
      `<text x="${width / 2}" y="12" text-anchor="middle" font-family="system-ui, sans-serif" ` +
      `font-size="11" font-weight="600" fill="#ffffff">${text}</text></svg>`
    uri = `data:image/svg+xml;utf8,${encodeURIComponent(svg)}`
    badgeCache.set(text, uri)
  }
  return uri
}

function nodeData(n: GraphNodeDto): ElementDefinition['data'] {
  const hidden = props.hiddenNeighbours.get(n.id) ?? 0
  return {
    id: n.id,
    kind: n.type,
    label: nodeLabel(n),
    color: n.type === 'event' ? colorForSeverity(n.severity ?? 3) : nodeColors[n.type],
    badge: hidden > 0 ? badge(hidden) : 'none',
  }
}

function edgeData(e: GraphEdgeDto): ElementDefinition['data'] {
  return {
    id: e.id,
    source: e.source,
    target: e.target,
    kind: e.type,
    label: e.type === 'involvedIn' ? (e.roles ?? []).map(labelForEventRole).join(', ') : '',
    confidence: e.confidence ?? 1,
  }
}

function predictedData(e: PredictedEdge): ElementDefinition['data'] {
  return { id: e.id, source: e.source, target: e.target, kind: 'predicted', label: '' }
}

function futureData(f: FutureEvent): ElementDefinition['data'] {
  const type = f.forecast.types[0]
  return {
    id: f.id,
    kind: 'future',
    label: `${type ? labelForEventType(type.type) : 'Next event'}?\n${percent(f.forecast.probability30)} in 30 days`,
    badge: 'none',
  }
}

// ── Style ──────────────────────────────────────────────────────────────────
const style: StylesheetJson = [
  {
    selector: 'node',
    style: {
      label: 'data(label)',
      'background-color': 'data(color)',
      color: '#e2e8f0',
      'font-size': 10,
      'text-valign': 'bottom',
      'text-margin-y': 5,
      'text-outline-color': graphBackground,
      'text-outline-width': 2,
      'text-max-width': '140px',
      'text-wrap': 'ellipsis',
      'min-zoomed-font-size': 6,
      'border-color': '#f8fafc',
      'border-width': 0,
    },
  },
  { selector: 'node[kind = "event"]', style: { shape: 'round-rectangle', width: 36, height: 24 } },
  { selector: 'node[kind = "person"]', style: { shape: 'ellipse', width: 28, height: 28 } },
  { selector: 'node[kind = "location"]', style: { shape: 'diamond', width: 30, height: 30 } },
  {
    selector: 'node',
    style: {
      'background-image': 'data(badge)',
      'background-fit': 'none',
      'background-clip': 'none',
      'background-image-containment': 'over',
      'background-position-x': '100%',
      'background-position-y': '0%',
      'background-offset-x': 12,
      'background-offset-y': -10,
      'bounds-expansion': 16,
    },
  },
  // Unfilled and dashed: a hypothesis, not a recorded event.
  {
    selector: 'node[kind = "future"]',
    style: {
      shape: 'round-rectangle',
      width: 36,
      height: 24,
      'background-color': graphBackground,
      'border-color': predictedColor,
      'border-width': 2,
      'border-style': 'dashed',
      color: '#f9a8d4',
      'text-wrap': 'wrap',
    },
  },
  { selector: 'node.center', style: { 'border-width': 4 } },
  { selector: 'node.chosen', style: { 'border-width': 3, 'border-color': '#a5b4fc' } },
  {
    selector: 'edge',
    style: {
      width: 1.5,
      'curve-style': 'straight',
      label: 'data(label)',
      color: '#cbd5e1',
      'font-size': 8,
      'text-rotation': 'autorotate',
      'text-outline-color': graphBackground,
      'text-outline-width': 2,
      'min-zoomed-font-size': 7,
    },
  },
  { selector: 'edge[kind = "involvedIn"]', style: { 'line-color': edgeColors.involvedIn } },
  { selector: 'edge[kind = "linkedTo"]', style: { 'line-color': edgeColors.linkedTo, width: 2.5 } },
  { selector: 'edge[kind = "locatedAt"]', style: { 'line-color': edgeColors.locatedAt, width: 1 } },
  {
    selector: 'edge[kind = "associatedWith"]',
    style: { 'line-color': edgeColors.associatedWith, width: 'mapData(confidence, 1, 5, 1.5, 6)' },
  },
  {
    selector: '.on-path',
    style: { 'underlay-color': '#a5b4fc', 'underlay-opacity': 0.35, 'underlay-padding': 6, 'z-index': 10 },
  },
  { selector: 'edge.on-path', style: { width: 4 } },
  // A connection picked in the card: amber, so it does not look like the selection.
  { selector: 'node.highlighted', style: { 'border-width': 3, 'border-color': '#fbbf24' } },
  {
    selector: 'edge.highlighted',
    style: { 'underlay-color': '#fbbf24', 'underlay-opacity': 0.45, 'underlay-padding': 4, 'z-index': 20 },
  },
  // Cytoscape's grey box while an element is pressed; the selection has its own border.
  { selector: 'node:active, edge:active', style: { 'overlay-opacity': 0 } },
  // Dashed lines are used only for predicted links: a hypothesis, not a recorded edge.
  {
    selector: 'edge[kind = "predicted"]',
    style: {
      'line-color': predictedColor,
      'line-style': 'dashed',
      'line-dash-pattern': [6, 4],
      width: 2,
      opacity: 0.85,
    },
  },
  { selector: '.faded, .off-path', style: { opacity: 0.15 } },
  { selector: '.filtered', style: { display: 'none' } },
]

// ── Keeping Cytoscape in step with the props ───────────────────────────────
function sync(): void {
  if (!cy) return
  const core = cy
  const future = props.futureEvents.filter((f) => props.nodes.some((n) => n.id === f.anchor))
  const nodeIds = new Set([...props.nodes, ...future].map((n) => n.id))
  const edgeIds = new Set([...props.edges, ...props.predictedEdges].map((e) => e.id))
  for (const f of future) edgeIds.add(futureEdgeId(f))
  const added: ElementDefinition[] = []
  let startsEmpty = false
  const spread = Math.sqrt(props.nodes.length) * 80

  core.batch(() => {
    core.edges().filter((e) => !edgeIds.has(e.id())).remove()
    core.nodes().filter((n) => !nodeIds.has(n.id())).remove()
    startsEmpty = core.nodes().empty()

    for (const n of props.nodes) {
      const existing = core.getElementById(n.id)
      if (existing.nonempty()) {
        existing.data(nodeData(n))
      } else {
        const position = (!startsEmpty && spawnPoint(n.id)) || scatter(spread)
        added.push({ group: 'nodes', data: nodeData(n), position })
      }
    }
    for (const e of props.edges) {
      if (core.getElementById(e.id).empty()) added.push({ group: 'edges', data: edgeData(e) })
    }
    for (const e of props.predictedEdges) {
      if (core.getElementById(e.id).empty() && nodeIds.has(e.source) && nodeIds.has(e.target)) {
        added.push({ group: 'edges', data: predictedData(e) })
      }
    }
    core.add(added)
    for (const f of future) {
      const existing = core.getElementById(f.id)
      if (existing.nonempty()) existing.data(futureData(f))
      else core.add({ group: 'nodes', data: futureData(f) })
      // The line starts at another event when the case's latest one was collapsed or expanded.
      core.getElementById(futureEdgeId(f)).remove()
      core.add({
        group: 'edges',
        data: { id: futureEdgeId(f), source: f.anchor, target: f.id, kind: 'predicted', label: '' },
      })
    }
    applyClasses()
  })

  if (added.some((a) => a.group === 'nodes')) runLayout(startsEmpty)
  else if (future.length) placeFuture(true)

  if (tooltip.value && !edgeIds.has(tooltip.value.edgeId) && !nodeIds.has(tooltip.value.edgeId)) tooltip.value = null
}

function futureEdgeId(f: FutureEvent): string {
  return `edge:${f.id}`
}

const FUTURE_DISTANCE = 100

/** Puts every possible next event next to its anchor, in the direction with the most free space. */
function placeFuture(reveal: boolean): void {
  if (!cy) return
  const core = cy
  for (const f of props.futureEvents) {
    const node = core.getElementById(f.id)
    const anchor = core.getElementById(f.anchor)
    if (node.empty() || anchor.empty()) continue
    const { x, y } = anchor.position()
    const others: { x: number; y: number }[] = []
    core.nodes().forEach((n) => {
      if (n.id() !== f.id) others.push({ ...n.position() })
    })
    let best = { x: x + FUTURE_DISTANCE, y }
    let room = -1
    for (let i = 0; i < 12; i++) {
      const a = (i * Math.PI) / 6
      const p = { x: x + Math.cos(a) * FUTURE_DISTANCE, y: y + Math.sin(a) * FUTURE_DISTANCE }
      const nearest = Math.min(...others.map((o) => Math.hypot(o.x - p.x, o.y - p.y)))
      if (nearest > room + 1) {
        room = nearest
        best = p
      }
    }
    node.position(best)
  }
  const drawn = core.nodes('[kind = "future"]')
  if (!reveal || drawn.empty()) return
  const box = drawn.boundingBox()
  const view = core.extent()
  if (box.x1 < view.x1 || box.x2 > view.x2 || box.y1 < view.y1 || box.y2 > view.y2) core.fit(undefined, 40)
}

/** Next to a neighbour already on screen, so an expansion grows out of the expanded node. */
function spawnPoint(id: string): { x: number; y: number } | undefined {
  for (const e of props.edges) {
    const other = e.source === id ? e.target : e.target === id ? e.source : null
    const neighbour = other ? cy?.getElementById(other) : undefined
    if (neighbour?.nonempty()) {
      const { x, y } = neighbour.position()
      return { x: x + (Math.random() - 0.5) * 40, y: y + (Math.random() - 0.5) * 40 }
    }
  }
  return undefined
}

/**
 * Somewhere in a square around the origin. Nodes left at one point would be drawn
 * on top of each other until the layout moves them, and Cytoscape warns about
 * every edge between them.
 */
function scatter(size: number): { x: number; y: number } {
  return { x: (Math.random() - 0.5) * size, y: (Math.random() - 0.5) * size }
}

function applyClasses(): void {
  if (!cy) return
  const pathNodes = new Set(props.path?.nodeIds)
  const pathEdges = new Set(props.path?.edgeIds)
  cy.batch(() => {
    cy!.nodes().forEach((n) => {
      n.toggleClass('center', n.id() === props.centerId)
      n.toggleClass('chosen', n.id() === props.selectedId)
      n.toggleClass('highlighted', n.id() === props.highlightedNodeId)
      const kind = n.data('kind')
      n.toggleClass('filtered', !props.visibleNodeTypes.includes(kind === 'future' ? 'event' : kind))
      n.toggleClass('on-path', pathNodes.has(n.id()))
      n.toggleClass('off-path', props.path !== null && !pathNodes.has(n.id()))
    })
    cy!.edges().forEach((e) => {
      const kind = e.data('kind')
      e.toggleClass('filtered', kind !== 'predicted' && !props.visibleEdgeTypes.includes(kind))
      e.toggleClass('highlighted', e.id() === props.highlightedEdgeId)
      e.toggleClass('on-path', pathEdges.has(e.id()))
      e.toggleClass('off-path', props.path !== null && !pathEdges.has(e.id()))
    })
  })
}

function runLayout(randomize: boolean): void {
  if (!cy) return
  layout?.stop()
  const options: FcoseOptions = {
    name: 'fcose',
    quality: 'default',
    randomize,
    animate: cy.nodes().length <= ANIMATION_LIMIT,
    animationDuration: 400,
    fit: true,
    padding: 40,
    nodeDimensionsIncludeLabels: true,
    idealEdgeLength: 90,
    nodeRepulsion: 8000,
  }
  // Predicted links must not pull persons together: the picture would suggest more than the data says.
  layout = cy.elements().not('edge[kind = "predicted"], node[kind = "future"]').layout(options)
  layout.one('layoutstop', () => placeFuture(true))
  layout.run()
}

watch(() => [props.nodes, props.edges, props.hiddenNeighbours, props.predictedEdges, props.futureEvents], sync)
watch(
  () => [
    props.centerId,
    props.selectedId,
    props.visibleNodeTypes,
    props.visibleEdgeTypes,
    props.path,
    props.highlightedEdgeId,
    props.highlightedNodeId,
  ],
  applyClasses,
  { deep: true },
)

/** Pans to a node picked outside the canvas (in the card) when it is off screen. */
function reveal(id: string | null): void {
  const node = id && cy ? cy.getElementById(id) : null
  if (!cy || !node || node.empty()) return
  const { x, y } = node.position()
  const view = cy.extent()
  const margin = 30 / cy.zoom()
  const inside =
    x > view.x1 + margin && x < view.x2 - margin && y > view.y1 + margin && y < view.y2 - margin
  if (!inside) cy.animate({ center: { eles: node } }, { duration: 300 })
}

watch(() => props.highlightedNodeId, reveal)
watch(() => props.selectedId, reveal)

// ── Edge tooltip ───────────────────────────────────────────────────────────
const tooltip = ref<{ edgeId: string; x: number; y: number } | null>(null)

/** Below and right of the click, or above / left of it near the edges of the canvas. */
const tooltipPlace = computed(() => {
  const t = tooltip.value
  const box = container.value
  if (!t || !box) return {}
  return {
    ...(t.x > box.clientWidth - 370 ? { right: `${box.clientWidth - t.x + 12}px` } : { left: `${t.x + 12}px` }),
    ...(t.y > box.clientHeight / 2 ? { bottom: `${box.clientHeight - t.y + 12}px` } : { top: `${t.y + 12}px` }),
  }
})

const tooltipEdge = computed(() => {
  const id = tooltip.value?.edgeId
  return id ? props.edges.find((e) => e.id === id) ?? null : null
})

const tooltipPredicted = computed(() => {
  const id = tooltip.value?.edgeId
  return id ? props.predictedEdges.find((e) => e.id === id) ?? null : null
})

const tooltipFuture = computed(() => {
  const id = tooltip.value?.edgeId
  return id ? props.futureEvents.find((f) => f.id === id || futureEdgeId(f) === id) ?? null : null
})

function nodeName(id: string): string {
  return props.nodes.find((n) => n.id === id)?.label ?? id
}

function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') tooltip.value = null
}

// ── Lifecycle ──────────────────────────────────────────────────────────────
onMounted(() => {
  if (!container.value) return
  cy = cytoscape({
    container: container.value,
    style,
    minZoom: 0.1,
    maxZoom: 4,
    boxSelectionEnabled: false,
    autounselectify: true,
  })

  cy.on('tap', 'node', (e) => {
    if (e.target.data('kind') === 'future') {
      tooltip.value = { edgeId: e.target.id(), x: e.renderedPosition.x, y: e.renderedPosition.y }
      return
    }
    tooltip.value = null
    emit('select', e.target.id())
  })
  cy.on('dbltap', 'node[kind != "future"]', (e) => emit('expand', e.target.id()))
  cy.on('tap', 'edge', (e) => {
    tooltip.value = { edgeId: e.target.id(), x: e.renderedPosition.x, y: e.renderedPosition.y }
  })
  cy.on('tap', (e) => {
    if (e.target === cy) {
      tooltip.value = null
      emit('select', null)
    }
  })
  cy.on('viewport', () => {
    tooltip.value = null
  })
  cy.on('mouseover', 'node', (e) => {
    cy!.elements().addClass('faded')
    e.target.closedNeighborhood().removeClass('faded')
  })
  cy.on('mouseout', 'node', () => {
    cy!.elements().removeClass('faded')
  })

  resizeObserver = new ResizeObserver(() => cy?.resize())
  resizeObserver.observe(container.value)
  window.addEventListener('keydown', onKeydown)
  sync()
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  resizeObserver?.disconnect()
  layout?.stop()
  cy?.destroy()
  cy = null
})

// ── Toolbar actions ────────────────────────────────────────────────────────
function fit(): void {
  cy?.fit(undefined, 40)
}

function relayout(): void {
  runLayout(true)
}

/** The whole graph, not only the visible part, at twice the screen resolution. */
async function exportPng(): Promise<Blob | null> {
  if (!cy) return null
  return cy.png({ output: 'blob-promise', full: true, scale: 2, bg: graphBackground })
}

defineExpose({ fit, relayout, exportPng })
</script>

<template>
  <div class="graph-canvas">
    <div ref="container" class="cy" :class="{ picking }" />
    <div
      v-if="tooltip && tooltipFuture"
      class="edge-tooltip predicted"
      :style="tooltipPlace"
      role="tooltip"
    >
      <div class="tooltip-title">Possible next event — hypothesis</div>
      <ForecastDetails :forecast="tooltipFuture.forecast" :run="tooltipFuture.run" compact />
      <div class="tooltip-note">Not recorded. The reasons are in the panel of any event of the case, on the Map page.</div>
    </div>
    <div
      v-else-if="tooltip && tooltipPredicted"
      class="edge-tooltip predicted"
      :style="{ left: `${tooltip.x + 12}px`, top: `${tooltip.y + 12}px` }"
      role="tooltip"
    >
      <div class="tooltip-title">Predicted link — hypothesis</div>
      <div class="tooltip-ends">
        {{ nodeName(tooltipPredicted.source) }} — {{ nodeName(tooltipPredicted.target) }}
      </div>
      <SuggestionExplanation
        v-if="tooltipPredicted.person"
        :suggestion="tooltipPredicted.person"
        :person-name="nodeName(tooltipPredicted.source)"
      />
      <EventSuggestionReasons
        v-else-if="tooltipPredicted.event"
        :probability="tooltipPredicted.event.probability"
        :factors="tooltipPredicted.event.factors"
        :shared-words="tooltipPredicted.event.sharedWords"
      />
      <div class="tooltip-note">
        Not recorded. Check it and link or dismiss it
        {{ tooltipPredicted.person ? 'on the Persons page' : 'in the event panel on the Map page' }}.
      </div>
    </div>
    <div
      v-else-if="tooltip && tooltipEdge"
      class="edge-tooltip"
      :style="{ left: `${tooltip.x + 12}px`, top: `${tooltip.y + 12}px` }"
      role="tooltip"
    >
      <div class="tooltip-title">{{ edgeTypeLabels[tooltipEdge.type] }}</div>
      <div class="tooltip-ends">{{ nodeName(tooltipEdge.source) }} — {{ nodeName(tooltipEdge.target) }}</div>
      <div v-if="tooltipEdge.roles?.length" class="tooltip-row">
        <span class="tooltip-label">Roles</span> {{ tooltipEdge.roles.map(labelForEventRole).join(', ') }}
      </div>
      <template v-if="tooltipEdge.type === 'associatedWith'">
        <div v-if="tooltipEdge.associationType" class="tooltip-row">
          <span class="tooltip-label">Type</span> {{ labelForAssociationType(tooltipEdge.associationType) }}
        </div>
        <div v-if="tooltipEdge.confidence" class="tooltip-row">
          <span class="tooltip-label">Confidence</span>
          {{ tooltipEdge.confidence }} — {{ labelForConfidence(tooltipEdge.confidence) }}
        </div>
      </template>
      <div v-if="tooltipEdge.note" class="tooltip-note">{{ tooltipEdge.note }}</div>
    </div>
  </div>
</template>

<style scoped>
.graph-canvas {
  position: relative;
  width: 100%;
  height: 100%;
}

.cy {
  position: absolute;
  inset: 0;
}

.cy.picking { cursor: crosshair; }

.edge-tooltip {
  position: absolute;
  z-index: 10;
  max-width: 280px;
  padding: 8px 10px;
  background: #1a1d27;
  border: 1px solid #2d3148;
  border-radius: 6px;
  box-shadow: 0 4px 16px rgba(0, 0, 0, 0.4);
  font-size: 0.8rem;
  color: #e2e8f0;
  pointer-events: none;
}

.tooltip-title {
  font-weight: 600;
  color: #a5b4fc;
  margin-bottom: 2px;
}

.tooltip-ends {
  color: #cbd5e1;
  margin-bottom: 4px;
}

.tooltip-row { color: #e2e8f0; }
.tooltip-label { color: #94a3b8; margin-right: 4px; }

.edge-tooltip.predicted {
  max-width: 340px;
  border-style: dashed;
  border-color: #f472b6;
}

.tooltip-note {
  margin-top: 4px;
  color: #cbd5e1;
  white-space: pre-line;
}
</style>
