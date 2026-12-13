<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { RouteLocationRaw } from 'vue-router'

import { labelForAssociationType, labelForConfidence } from '@/composables/useAssociationType'
import { formatDateTimeEU } from '@/composables/useDateTime'
import { labelForEventRole } from '@/composables/useEventRole'
import { labelForEventType } from '@/composables/useEventType'
import { colorForSeverity, labelForSeverity } from '@/composables/useSeverity'
import { edgeColors, edgeTypeLabels, edgeTypes, nodeColors, nodeTypeLabels } from '@/composables/useGraphStyle'
import type { GraphEdgeDto, GraphEdgeType, GraphNodeDto } from '@/types/api'

/**
 * The panel next to the graph for the selected node: what it is, how many of its
 * neighbours are not on screen, what can be done with it, and its connections on
 * screen. A click on a connection only lights it up, so the list stays and can be
 * walked through; the → (or a double click) opens the neighbour's card.
 */

const props = defineProps<{
  node: GraphNodeDto
  hidden: number
  isCenter: boolean
  /** Whether the screen still has room for more nodes. */
  hasRoom: boolean
  /** Whether collapsing would remove anything. */
  canCollapse: boolean
  isLoading: boolean
  /** A path from this node is waiting for its other end. */
  isPickingPath: boolean
  /** The lines on screen; the card picks those of this node. */
  edges: GraphEdgeDto[]
  nodes: Map<string, GraphNodeDto>
  highlightedEdgeId: string | null
}>()

const emit = defineEmits<{
  expand: []
  collapse: []
  center: []
  findPath: []
  close: []
  /** Light up a connection without leaving this card. */
  highlight: [nodeId: string, edgeId: string]
  /** Open the card of the node at the other end. */
  open: [nodeId: string, edgeId: string]
}>()

const typeLabel = computed(() => nodeTypeLabels[props.node.type].replace(/s$/, ''))

const chipColor = computed(() =>
  props.node.type === 'event' ? colorForSeverity(props.node.severity ?? 3) : nodeColors[props.node.type],
)

/** Where the node's own page is; places have none. */
const openTarget = computed<RouteLocationRaw | null>(() => {
  switch (props.node.type) {
    case 'event':
      return { name: 'map', query: { event: props.node.entityId } }
    case 'person':
      return { name: 'persons', query: { person: props.node.entityId } }
    default:
      return null
  }
})

// ── Connections ────────────────────────────────────────────────────────────
const CONNECTIONS_SHOWN = 10

interface Connection {
  edgeId: string
  node: GraphNodeDto
  detail: string | null
  note: string | null
  confidence: number
}

function groupTitle(type: GraphEdgeType): string {
  if (type === 'involvedIn' && props.node.type === 'event') return 'People involved'
  if (type === 'locatedAt' && props.node.type === 'location') return 'Events here'
  return edgeTypeLabels[type]
}

function describe(edge: GraphEdgeDto): Pick<Connection, 'detail' | 'note'> {
  switch (edge.type) {
    case 'involvedIn':
      return { detail: edge.roles?.map(labelForEventRole).join(', ') || null, note: null }
    case 'associatedWith': {
      const confidence = edge.confidence ?? 1
      const type = edge.associationType ? labelForAssociationType(edge.associationType) : 'Associated'
      return {
        detail: `${type}, confidence ${confidence} (${labelForConfidence(confidence)})`,
        note: edge.note ?? null,
      }
    }
    case 'linkedTo':
      return { detail: null, note: edge.note ?? null }
    default:
      return { detail: null, note: null }
  }
}

/** Strongest associations first, then the newest events, then by name. */
function compare(a: Connection, b: Connection): number {
  return (
    b.confidence - a.confidence ||
    (b.node.occurredAt ?? '').localeCompare(a.node.occurredAt ?? '') ||
    a.node.label.localeCompare(b.node.label)
  )
}

const groups = computed(() => {
  const byType = new Map<GraphEdgeType, Connection[]>()
  for (const edge of props.edges) {
    const otherId =
      edge.source === props.node.id ? edge.target : edge.target === props.node.id ? edge.source : null
    const other = otherId ? props.nodes.get(otherId) : undefined
    if (!other) continue
    const list = byType.get(edge.type) ?? []
    list.push({ edgeId: edge.id, node: other, confidence: edge.confidence ?? 0, ...describe(edge) })
    byType.set(edge.type, list)
  }
  return edgeTypes
    .filter((type) => byType.has(type))
    .map((type) => ({ type, title: groupTitle(type), items: byType.get(type)!.sort(compare) }))
})

const expanded = ref(new Set<GraphEdgeType>())
watch(
  () => props.node.id,
  () => (expanded.value = new Set()),
)

function shown(type: GraphEdgeType, items: Connection[]): Connection[] {
  return expanded.value.has(type) ? items : items.slice(0, CONNECTIONS_SHOWN)
}

function toggle(type: GraphEdgeType): void {
  const next = new Set(expanded.value)
  if (!next.delete(type)) next.add(type)
  expanded.value = next
}

const expandTitle = computed(() => {
  if (props.hidden === 0) return 'All neighbours are already on screen'
  if (!props.hasRoom) return 'Too many nodes on screen; collapse something first'
  return 'Show the neighbours that are not on screen yet (or double-click the node)'
})
</script>

<template>
  <aside class="node-card" role="complementary">
    <header class="panel-header">
      <div class="header-left">
        <span class="type-chip" :style="{ background: chipColor }">{{ typeLabel }}</span>
        <h2 class="panel-title">{{ node.label }}</h2>
      </div>
      <button class="icon-btn" aria-label="Close panel" @click="emit('close')">✕</button>
    </header>

    <section class="panel-section">
      <template v-if="node.type === 'event'">
        <div v-if="node.eventType" class="meta-row">
          <span class="meta-label">Type</span>
          <span class="meta-value">{{ labelForEventType(node.eventType) }}</span>
        </div>
        <div v-if="node.occurredAt" class="meta-row">
          <span class="meta-label">Occurred</span>
          <span class="meta-value">{{ formatDateTimeEU(node.occurredAt) }}</span>
        </div>
        <div v-if="node.severity" class="meta-row">
          <span class="meta-label">Severity</span>
          <span class="meta-value">{{ node.severity }} — {{ labelForSeverity(node.severity) }}</span>
        </div>
      </template>
      <template v-else-if="node.type === 'location'">
        <div class="meta-row">
          <span class="meta-label">Address</span>
          <span class="meta-value">{{ node.address ?? 'No address' }}</span>
        </div>
        <div class="meta-row">
          <span class="meta-label">Events here</span>
          <span class="meta-value">{{ node.eventCount ?? 0 }}</span>
        </div>
      </template>
      <div class="meta-row">
        <span class="meta-label">Not shown</span>
        <span class="meta-value">
          {{ hidden === 0 ? 'all neighbours are on screen' : `${hidden} neighbour${hidden === 1 ? '' : 's'}` }}
        </span>
      </div>
      <div v-if="isCenter" class="meta-row">
        <span class="meta-label" />
        <span class="meta-value muted">The graph was opened from this node.</span>
      </div>
    </section>

    <section class="panel-section actions">
      <button
        class="btn primary small"
        :disabled="hidden === 0 || !hasRoom || isLoading"
        :title="expandTitle"
        @click="emit('expand')"
      >
        Expand
      </button>
      <button
        class="btn ghost small"
        :disabled="!canCollapse"
        :title="canCollapse ? 'Hide the neighbours connected only to this node' : 'Nothing to collapse'"
        @click="emit('collapse')"
      >
        Collapse
      </button>
      <button
        class="btn ghost small"
        :disabled="isCenter"
        title="Open the graph again from this node"
        @click="emit('center')"
      >
        Center here
      </button>
      <button
        class="btn ghost small"
        :disabled="isPickingPath"
        title="The shortest connection from this node to another one"
        @click="emit('findPath')"
      >
        Find path to…
      </button>
      <RouterLink v-if="openTarget" :to="openTarget" class="btn ghost small">Open</RouterLink>
    </section>

    <section v-if="groups.length" class="panel-section">
      <h3 class="section-title">Connections</h3>
      <div v-for="group in groups" :key="group.type" class="conn-group">
        <div class="conn-group-title">
          <span class="conn-swatch" :style="{ background: edgeColors[group.type] }" />
          {{ group.title }} <span class="muted">· {{ group.items.length }}</span>
        </div>
        <ul class="conn-list">
          <li
            v-for="item in shown(group.type, group.items)"
            :key="item.edgeId"
            class="conn-item"
            :class="{ active: item.edgeId === highlightedEdgeId }"
          >
            <button
              class="conn-row"
              title="Highlight in the graph; double-click to open"
              @click="emit('highlight', item.node.id, item.edgeId)"
              @dblclick="emit('open', item.node.id, item.edgeId)"
            >
              <span class="conn-name">{{ item.node.label }}</span>
              <span v-if="item.detail" class="conn-detail"> — {{ item.detail }}</span>
              <span v-if="item.note" class="conn-note">{{ item.note }}</span>
            </button>
            <button
              class="conn-open"
              :aria-label="`Open ${item.node.label}`"
              title="Open its card"
              @click="emit('open', item.node.id, item.edgeId)"
            >
              →
            </button>
          </li>
        </ul>
        <button v-if="group.items.length > CONNECTIONS_SHOWN" class="link-btn" @click="toggle(group.type)">
          {{ expanded.has(group.type) ? 'Show fewer' : `Show all (${group.items.length})` }}
        </button>
      </div>
    </section>
  </aside>
</template>

<style scoped>
.node-card {
  width: 320px;
  height: 100%;
  background: #1a1d27;
  border-left: 1px solid #2d3148;
  color: #e2e8f0;
  display: flex;
  flex-direction: column;
  overflow-y: auto;
  flex-shrink: 0;
}

.panel-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  padding: 14px 16px;
  border-bottom: 1px solid #2d3148;
  gap: 8px;
}

.header-left {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 6px;
  min-width: 0;
}

.type-chip {
  padding: 1px 8px;
  border-radius: 999px;
  color: #0f172a;
  font-size: 0.7rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.05em;
}

.panel-title {
  font-size: 0.95rem;
  font-weight: 600;
  color: #f1f5f9;
  line-height: 1.35;
  word-break: break-word;
}

.icon-btn {
  background: transparent;
  border: none;
  color: #94a3b8;
  cursor: pointer;
  font-size: 0.9rem;
  padding: 4px 8px;
  border-radius: 4px;
  flex-shrink: 0;
}

.icon-btn:hover { background: #2d3148; color: #e2e8f0; }

.panel-section {
  padding: 14px 16px;
  border-bottom: 1px solid #2d3148;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.meta-row { display: flex; gap: 10px; font-size: 0.85rem; }
.meta-label { color: #94a3b8; min-width: 90px; flex-shrink: 0; }
.meta-value { color: #e2e8f0; word-break: break-word; }
.muted { color: #94a3b8; }

.actions {
  flex-direction: row;
  flex-wrap: wrap;
  gap: 8px;
}

.btn {
  padding: 6px 12px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.8rem;
  cursor: pointer;
  text-decoration: none;
  line-height: 1.2;
}

.btn.small { padding: 4px 10px; }
.btn.ghost { background: #232735; color: #e2e8f0; border-color: #2d3148; }
.btn.ghost:hover:not(:disabled) { background: #2d3148; }
.btn.primary { background: #6366f1; color: white; }
.btn.primary:hover:not(:disabled) { background: #4f46e5; }
.btn:disabled { opacity: 0.55; cursor: not-allowed; }

.section-title {
  font-size: 0.75rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: #94a3b8;
}

.conn-group { display: flex; flex-direction: column; gap: 4px; }
.conn-group + .conn-group { margin-top: 6px; }

.conn-group-title {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 0.8rem;
  font-weight: 600;
  color: #cbd5e1;
}

.conn-swatch { width: 10px; height: 10px; border-radius: 2px; flex-shrink: 0; }

.conn-list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 2px; }

.conn-item {
  display: flex;
  align-items: stretch;
  border-left: 3px solid transparent;
  border-radius: 4px;
}

.conn-item:hover { background: #232735; }
.conn-item.active { border-left-color: #fbbf24; background: #232735; }

.conn-row {
  flex: 1;
  min-width: 0;
  background: transparent;
  border: none;
  color: #e2e8f0;
  text-align: left;
  font-size: 0.82rem;
  padding: 4px 6px;
  cursor: pointer;
  word-break: break-word;
  user-select: none;
}

.conn-detail { color: #94a3b8; }
.conn-note { display: block; color: #94a3b8; font-style: italic; font-size: 0.78rem; }

.conn-open {
  background: transparent;
  border: none;
  color: #94a3b8;
  cursor: pointer;
  padding: 0 8px;
  border-radius: 4px;
}

.conn-open:hover { color: #e2e8f0; background: #2d3148; }

.link-btn {
  align-self: flex-start;
  background: transparent;
  border: none;
  color: #a5b4fc;
  font-size: 0.78rem;
  cursor: pointer;
  padding: 2px 6px;
}

.link-btn:hover { text-decoration: underline; }
</style>
