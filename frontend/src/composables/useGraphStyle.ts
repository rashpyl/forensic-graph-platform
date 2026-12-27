import type { GraphEdgeType, GraphNodeType } from '@/types/api'

/**
 * Names and colours of the graph's node and edge kinds, shared by the canvas,
 * its legend and the filters. Events are coloured by severity (`useSeverity`).
 */
export const nodeTypeLabels: Record<GraphNodeType, string> = {
  event: 'Events',
  person: 'Persons',
  location: 'Places',
}

export const nodeTypes = Object.keys(nodeTypeLabels) as GraphNodeType[]

export const edgeTypeLabels: Record<GraphEdgeType, string> = {
  involvedIn: 'Involved in',
  linkedTo: 'Linked to',
  locatedAt: 'Located at',
  associatedWith: 'Associated with',
}

export const edgeTypes = Object.keys(edgeTypeLabels) as GraphEdgeType[]

export const nodeColors: Record<Exclude<GraphNodeType, 'event'>, string> = {
  person: '#818cf8', // indigo-400
  location: '#2dd4bf', // teal-400
}

export const edgeColors: Record<GraphEdgeType, string> = {
  involvedIn: '#94a3b8', // slate-400
  linkedTo: '#f59e0b', // amber-500
  locatedAt: '#475569', // slate-600
  associatedWith: '#c084fc', // purple-400
}

/** Predicted links (suggested associations): pink and dashed, unlike any recorded edge. */
export const predictedColor = '#f472b6' // pink-400

/** Page background; also the background of exported PNGs and the outline behind labels. */
export const graphBackground = '#0f1117'
