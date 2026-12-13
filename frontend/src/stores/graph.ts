import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { graphApi } from '@/services/graphApi'
import { formatApiError } from '@/services/apiError'
import type { GraphDto, GraphEdgeDto, GraphNodeDto } from '@/types/api'

/** Most nodes on screen at once; above that the picture is unreadable and the layout slow. */
export const MAX_NODES = 300

/** Nodes asked for when a graph is opened; the server flags anything it had to cut off. */
export const NEIGHBORHOOD_LIMIT = 150

/** The smallest limit the server accepts. */
const MIN_LIMIT = 10

export const TOO_MANY_NODES = 'Too many nodes on screen. Collapse something or start from another node.'

/** Longest paths offered, in edges ("steps"). The server allows 1–6. */
export const PATH_DEPTHS = [2, 4, 6] as const
export const DEFAULT_PATH_DEPTH = 4

export interface PathOptions {
  maxDepth: number
  /** Do not pass through places or persons who are only officers in their events. */
  ignorePlacesAndOfficers: boolean
}

function noPathMessage(options: PathOptions): string {
  const without = options.ignorePlacesAndOfficers ? ' without places and officers' : ''
  return `No connection within ${options.maxDepth} steps${without}.`
}

/** A shortest path shown over the graph: its nodes from start to end, and its edges. */
export interface GraphPath {
  nodeIds: string[]
  edgeIds: string[]
}

/**
 * The graph on the Graph page: nodes and edges by id, the centre and depth it was
 * opened with, and whatever was expanded or collapsed since. It lives in a store,
 * so leaving the page and coming back shows the same picture; {@link reset} on
 * sign-out makes sure the next user does not see it.
 *
 * The server's `hiddenNeighbours` counts neighbours missing from *its* response and
 * goes stale once responses are merged. The store therefore remembers each node's
 * degree (hidden + edges in the response) and derives what is hidden from the edges
 * on screen.
 */
export const useGraphStore = defineStore('graph', () => {
  const nodes = ref(new Map<string, GraphNodeDto>())
  const edges = ref(new Map<string, GraphEdgeDto>())
  const degrees = ref(new Map<string, number>())
  const centerId = ref<string | null>(null)
  const depth = ref(1)
  const truncated = ref(false)
  /** The graph could not be loaded; the page shows this instead of a graph. */
  const loadError = ref<string | null>(null)
  /** Expanding failed or there is no room; shown over the graph, which stays as it was. */
  const actionError = ref<string | null>(null)
  const path = ref<GraphPath | null>(null)
  const pendingRequests = ref(0)
  const isLoading = computed(() => pendingRequests.value > 0)

  // Bumped by every load() and reset(). A response is dropped when the graph it was
  // asked for has been replaced since; expansions of the same graph all merge.
  let generation = 0
  // Bumped by every findPath(); only the latest search may show its path.
  let pathSearch = 0

  const nodeList = computed(() => [...nodes.value.values()])
  const edgeList = computed(() => [...edges.value.values()])

  /** Neighbours of every node among the nodes on screen. */
  const adjacency = computed(() => {
    const result = new Map<string, Set<string>>()
    for (const id of nodes.value.keys()) result.set(id, new Set())
    for (const e of edges.value.values()) {
      result.get(e.source)?.add(e.target)
      result.get(e.target)?.add(e.source)
    }
    return result
  })

  /** For every node on screen, how many of its neighbours are not. */
  const hiddenNeighbours = computed(() => {
    const result = new Map<string, number>()
    for (const [id, shown] of adjacency.value) {
      result.set(id, Math.max(0, (degrees.value.get(id) ?? 0) - shown.size))
    }
    return result
  })

  function empty(): void {
    nodes.value = new Map()
    edges.value = new Map()
    degrees.value = new Map()
    truncated.value = false
    path.value = null
  }

  /** Forgets the graph, e.g. on sign-out; responses still on the way are dropped. */
  function reset(): void {
    generation++
    empty()
    centerId.value = null
    depth.value = 1
    loadError.value = null
    actionError.value = null
  }

  /** Replaces the graph with the neighbourhood of `node` up to `newDepth` edges. */
  async function load(node: string, newDepth: number): Promise<void> {
    const current = ++generation
    pendingRequests.value++
    loadError.value = null
    actionError.value = null
    try {
      const graph = await graphApi.neighborhood(node, newDepth, NEIGHBORHOOD_LIMIT)
      if (current !== generation) return
      empty()
      truncated.value = graph.truncated
      mergeGraph(graph)
    } catch (err) {
      if (current !== generation) return
      empty()
      loadError.value = formatApiError(err)
    } finally {
      pendingRequests.value--
      if (current === generation) {
        centerId.value = node
        depth.value = newDepth
      }
    }
  }

  /** Adds the direct neighbours of `id` to the graph, as long as there is room on screen. */
  async function expand(id: string): Promise<void> {
    const room = MAX_NODES - nodes.value.size
    if (room <= 0) {
      actionError.value = TOO_MANY_NODES
      return
    }

    const current = generation
    pendingRequests.value++
    actionError.value = null
    try {
      // The expanded node itself counts towards the server's limit.
      const limit = Math.min(NEIGHBORHOOD_LIMIT, Math.max(MIN_LIMIT, room + 1))
      const graph = await graphApi.neighborhood(id, 1, limit)
      // Also dropped when the node was collapsed away in the meantime.
      const expanded = nodes.value.get(id)
      if (current !== generation || !expanded) return
      mergeGraph(graph, expanded.depth)
      if ((hiddenNeighbours.value.get(id) ?? 0) > 0 && nodes.value.size >= MAX_NODES) {
        actionError.value = TOO_MANY_NODES
      }
    } catch (err) {
      if (current === generation) actionError.value = formatApiError(err)
    } finally {
      pendingRequests.value--
    }
  }

  /**
   * Adds the nodes and edges of `graph` that are not on screen yet, nearest first and
   * only up to {@link MAX_NODES}; edges to nodes left out are dropped. Depths are
   * shifted by `baseDepth` (the depth of the expanded node), and a node already on
   * screen keeps the smaller depth. Returns the number of nodes added.
   */
  function mergeGraph(graph: Pick<GraphDto, 'nodes' | 'edges'>, baseDepth = 0): number {
    const shownInResponse = new Map<string, number>()
    for (const e of graph.edges) {
      shownInResponse.set(e.source, (shownInResponse.get(e.source) ?? 0) + 1)
      shownInResponse.set(e.target, (shownInResponse.get(e.target) ?? 0) + 1)
    }

    let added = 0
    for (const node of graph.nodes) {
      const existing = nodes.value.get(node.id)
      if (!existing && nodes.value.size >= MAX_NODES) continue
      if (!existing) added++
      const nodeDepth = Math.min(existing?.depth ?? Infinity, baseDepth + node.depth)
      nodes.value.set(node.id, { ...node, depth: nodeDepth })
      degrees.value.set(node.id, node.hiddenNeighbours + (shownInResponse.get(node.id) ?? 0))
    }

    for (const e of graph.edges) {
      if (nodes.value.has(e.source) && nodes.value.has(e.target)) edges.value.set(e.id, e)
    }
    return added
  }

  /**
   * Finds the shortest path from `from` (a node on screen) to `to` (on screen or not)
   * and shows it, adding the nodes of the path that are missing.
   */
  async function findPath(
    from: string,
    to: string,
    options: PathOptions = { maxDepth: DEFAULT_PATH_DEPTH, ignorePlacesAndOfficers: false },
  ): Promise<void> {
    const current = generation
    const search = ++pathSearch
    pendingRequests.value++
    actionError.value = null
    path.value = null
    try {
      const result = await graphApi.path(from, to, options.maxDepth, options.ignorePlacesAndOfficers)
      const start = nodes.value.get(from)
      if (current !== generation || search !== pathSearch || !start) return
      if (!result.found) {
        actionError.value = noPathMessage(options)
        return
      }
      const missing = result.nodes.filter((n) => !nodes.value.has(n.id)).length
      if (nodes.value.size + missing > MAX_NODES) {
        actionError.value = TOO_MANY_NODES
        return
      }
      mergeGraph(result, start.depth)
      path.value = {
        nodeIds: [...result.nodes].sort((a, b) => a.depth - b.depth).map((n) => n.id),
        edgeIds: result.edges.map((e) => e.id),
      }
    } catch (err) {
      if (current === generation && search === pathSearch) actionError.value = formatApiError(err)
    } finally {
      pendingRequests.value--
    }
  }

  function clearPath(): void {
    pathSearch++
    path.value = null
  }

  /** Neighbours of `id` that are connected to nothing else on screen; never the centre. */
  function leavesOf(id: string): string[] {
    return [...(adjacency.value.get(id) ?? [])].filter(
      (n) => n !== centerId.value && adjacency.value.get(n)?.size === 1,
    )
  }

  /** The reverse of {@link expand}: removes {@link leavesOf} `id`; a path broken by that is cleared. */
  function collapse(id: string): void {
    const leaves = leavesOf(id)
    if (leaves.some((leaf) => path.value?.nodeIds.includes(leaf))) path.value = null
    for (const leaf of leaves) {
      nodes.value.delete(leaf)
      degrees.value.delete(leaf)
      for (const [edgeId, e] of edges.value) {
        if (e.source === leaf || e.target === leaf) edges.value.delete(edgeId)
      }
    }
    if (actionError.value === TOO_MANY_NODES) actionError.value = null
  }

  return {
    nodes,
    edges,
    nodeList,
    edgeList,
    centerId,
    depth,
    truncated,
    loadError,
    actionError,
    path,
    isLoading,
    hiddenNeighbours,
    load,
    expand,
    mergeGraph,
    leavesOf,
    collapse,
    findPath,
    clearPath,
    reset,
  }
})
