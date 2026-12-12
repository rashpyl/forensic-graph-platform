<script setup lang="ts">
import { computed } from 'vue'
import type { RouteLocationRaw } from 'vue-router'

import { formatDateTimeEU } from '@/composables/useDateTime'
import { labelForEventType } from '@/composables/useEventType'
import { colorForSeverity, labelForSeverity } from '@/composables/useSeverity'
import { nodeColors, nodeTypeLabels } from '@/composables/useGraphStyle'
import type { GraphNodeDto } from '@/types/api'

/**
 * The panel next to the graph for the selected node: what it is, how many of its
 * neighbours are not on screen, and what can be done with it.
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
}>()

const emit = defineEmits<{
  expand: []
  collapse: []
  center: []
  findPath: []
  close: []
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
</style>
