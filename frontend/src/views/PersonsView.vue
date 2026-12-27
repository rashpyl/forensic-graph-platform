<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'

import { usePersonsStore } from '@/stores/persons'
import { useAuthStore } from '@/stores/auth'
import { useUiStore } from '@/stores/ui'
import { formatApiError } from '@/services/apiError'
import PersonAssociations from '@/components/PersonAssociations.vue'
import PossibleAssociations from '@/components/PossibleAssociations.vue'
import type { PersonDto } from '@/types/api'

/**
 * Secondary page listing every known person, with a client-side search box.
 * The map is the primary UX; this page exists so the user can browse and
 * groom the person catalogue without going through an event assignment.
 * Clicking a name expands the row with the person's associations and,
 * for editors, the edit and delete actions. `?person={id}` (e.g. Open on the
 * Graph page) expands that person's row.
 */

const route = useRoute()
const router = useRouter()
const personsStore = usePersonsStore()
const uiStore = useUiStore()
const { canEdit } = storeToRefs(useAuthStore())
const { persons, isLoading, error } = storeToRefs(personsStore)
const { isNewPersonDialogOpen } = storeToRefs(uiStore)

const query = ref('')
const deleteError = ref<string | null>(null)
const openError = ref<string | null>(null)
const expanded = ref(new Set<string>())
/** Per-person counter; bumping it makes that person's association list reload. */
const refreshKeys = ref<Record<string, number>>({})
const suggestionKeys = ref<Record<string, number>>({})
const confirmingDeleteId = ref<string | null>(null)
const isDeleting = ref(false)

const filtered = computed<PersonDto[]>(() => {
  const q = query.value.trim().toLowerCase()
  if (!q) return persons.value
  return persons.value.filter((p) => {
    const full = `${p.firstName} ${p.lastName}`.toLowerCase()
    return (
      full.includes(q) ||
      p.citizenships.some((c) => c.toLowerCase().includes(q)) ||
      p.passportNumbers.some((n) => n.toLowerCase().includes(q)) ||
      p.phones.some((n) => n.toLowerCase().includes(q))
    )
  })
})

onMounted(async () => {
  try {
    await personsStore.fetchAll()
  } catch {
    // error state surfaces via the store.
    return
  }
  // Only now: the full list would replace a person loaded on its own.
  await openPersonFromQuery()
})

watch(() => route.query.person, () => void openPersonFromQuery())

/** Opens the person in `?person=` and drops the parameter, so it is not applied again. */
async function openPersonFromQuery(): Promise<void> {
  const id = route.query.person
  if (typeof id !== 'string') return
  void router.replace({ query: { ...route.query, person: undefined } })
  await openPerson(id)
}

function toggle(id: string): void {
  if (expanded.value.has(id)) {
    expanded.value.delete(id)
    if (confirmingDeleteId.value === id) confirmingDeleteId.value = null
  } else {
    expanded.value.add(id)
  }
}

function refreshAssociations(ids: string[]): void {
  for (const id of ids) {
    refreshKeys.value[id] = (refreshKeys.value[id] ?? 0) + 1
  }
}

function refreshSuggestions(ids: string[]): void {
  for (const id of ids) {
    suggestionKeys.value[id] = (suggestionKeys.value[id] ?? 0) + 1
  }
}

/**
 * A recorded association changes the suggestions of both persons and of everyone who
 * shares a contact with them; the open rows are few, so all of them are reloaded.
 */
function associationsChanged(ids: string[]): void {
  refreshAssociations(ids)
  refreshSuggestions([...expanded.value])
}

// A renamed person appears under the new name in the other open association lists.
watch(isNewPersonDialogOpen, (open) => {
  if (!open) refreshAssociations([...expanded.value])
})

/** Expands the given person's row and scrolls to it, clearing a filter that hides it. */
async function openPerson(id: string): Promise<void> {
  openError.value = null
  if (!persons.value.some((p) => p.id === id)) {
    // Beyond the first page, or created since the list was loaded.
    try {
      await personsStore.fetchOne(id)
    } catch (err) {
      openError.value = formatApiError(err)
      return
    }
  }
  if (!filtered.value.some((p) => p.id === id)) {
    query.value = ''
  }
  expanded.value.add(id)
  await nextTick()
  document.getElementById(`person-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
}

async function remove(p: PersonDto) {
  isDeleting.value = true
  deleteError.value = null
  try {
    await personsStore.remove(p.id)
    confirmingDeleteId.value = null
    expanded.value.delete(p.id)
    // Associations with the deleted person disappear from the other open rows.
    refreshAssociations([...expanded.value])
  } catch (err) {
    deleteError.value = formatApiError(err)
  } finally {
    isDeleting.value = false
  }
}
</script>

<template>
  <div class="persons-view">
    <header class="page-header">
      <h1>Persons</h1>
      <button v-if="canEdit" class="btn primary" @click="uiStore.openNewPersonDialog()">
        <span class="btn-icon">＋</span> New Person
      </button>
    </header>

    <div class="search-row">
      <input
        v-model="query"
        type="search"
        placeholder="Filter by name, citizenship, passport, or phone…"
        class="search-input"
      />
      <span class="result-count">
        {{ filtered.length }} of {{ persons.length }}
      </span>
    </div>

    <div v-if="isLoading" class="status">Loading persons…</div>
    <div v-else-if="error" class="status error">Could not load persons: {{ error }}</div>

    <div v-if="deleteError" class="status error">{{ deleteError }}</div>
    <div v-if="openError" class="status error">Could not open the person: {{ openError }}</div>

    <div v-if="!isLoading && !error" class="table-wrap">
      <table class="persons-table">
        <thead>
          <tr>
            <th>Name</th>
            <th>Citizenships</th>
            <th>Passports</th>
            <th>Phones</th>
          </tr>
        </thead>
        <tbody>
          <template v-for="p in filtered" :key="p.id">
            <tr :id="`person-${p.id}`" :class="{ 'is-expanded': expanded.has(p.id) }">
              <td class="name-cell">
                <button
                  class="name-toggle"
                  :aria-expanded="expanded.has(p.id)"
                  @click="toggle(p.id)"
                >
                  <span class="chevron">{{ expanded.has(p.id) ? '▾' : '▸' }}</span>
                  <span class="full-name">{{ p.firstName }} {{ p.lastName }}</span>
                </button>
                <span v-if="p.physicalDescription" class="physical">{{ p.physicalDescription }}</span>
              </td>
              <td>
                <span v-for="c in p.citizenships" :key="c" class="chip">{{ c }}</span>
                <span v-if="!p.citizenships.length" class="empty">—</span>
              </td>
              <td>
                <span v-for="n in p.passportNumbers" :key="n" class="chip mono">{{ n }}</span>
                <span v-if="!p.passportNumbers.length" class="empty">—</span>
              </td>
              <td>
                <span v-for="n in p.phones" :key="n" class="chip mono">{{ n }}</span>
                <span v-if="!p.phones.length" class="empty">—</span>
              </td>
            </tr>
            <tr v-if="expanded.has(p.id)" class="detail-row">
              <td colspan="4">
                <div class="detail">
                  <div class="detail-actions">
                    <button v-if="canEdit" class="btn small ghost" @click="uiStore.openEditPersonDialog(p)">
                      ✎ Edit person
                    </button>
                    <RouterLink
                      class="btn small ghost"
                      :to="{ name: 'graph', query: { node: `person:${p.id}` } }"
                    >
                      Show in graph
                    </RouterLink>
                  </div>

                  <PersonAssociations
                    :person-id="p.id"
                    :refresh-key="refreshKeys[p.id] ?? 0"
                    @open-person="openPerson"
                    @changed="associationsChanged"
                  />

                  <PossibleAssociations
                    :person-id="p.id"
                    :person-name="`${p.firstName} ${p.lastName}`"
                    :refresh-key="suggestionKeys[p.id] ?? 0"
                    @open-person="openPerson"
                    @confirmed="associationsChanged"
                    @dismissed="refreshSuggestions"
                  />

                  <section v-if="canEdit" class="danger-zone">
                    <h3 class="block-title danger">Danger zone</h3>
                    <div v-if="confirmingDeleteId === p.id" class="confirm">
                      <span>
                        Delete {{ p.firstName }} {{ p.lastName }}? Their event assignments and
                        associations will be removed as well.
                      </span>
                      <button class="btn small danger" :disabled="isDeleting" @click="remove(p)">
                        {{ isDeleting ? 'Deleting…' : 'Delete' }}
                      </button>
                      <button class="btn small ghost" :disabled="isDeleting" @click="confirmingDeleteId = null">
                        Cancel
                      </button>
                    </div>
                    <button v-else class="btn small danger" @click="confirmingDeleteId = p.id">
                      Delete person
                    </button>
                  </section>
                </div>
              </td>
            </tr>
          </template>
          <tr v-if="!filtered.length">
            <td colspan="4" class="empty-row">No persons match the current filter.</td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
.persons-view {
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
  margin-bottom: 16px;
}

.page-header h1 {
  font-size: 1.4rem;
  color: #f1f5f9;
  font-weight: 600;
}

.search-row {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: 16px;
}

.search-input {
  flex: 1;
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 8px 12px;
  border-radius: 6px;
  font: inherit;
  font-size: 0.9rem;
}

.search-input:focus {
  outline: none;
  border-color: #6366f1;
}

.result-count {
  color: #94a3b8;
  font-size: 0.85rem;
}

.status {
  padding: 10px 14px;
  border-radius: 6px;
  background: #1a1d27;
  border: 1px solid #2d3148;
  color: #cbd5e1;
  font-size: 0.9rem;
  margin-bottom: 12px;
}

.status.error {
  background: rgba(153, 27, 27, 0.25);
  border-color: #ef4444;
  color: #fecaca;
}

.table-wrap {
  overflow-x: auto;
  border: 1px solid #2d3148;
  border-radius: 8px;
}

.persons-table {
  width: 100%;
  border-collapse: collapse;
  background: #1a1d27;
}

.persons-table th,
.persons-table td {
  text-align: left;
  padding: 10px 14px;
  border-bottom: 1px solid #2d3148;
  font-size: 0.85rem;
  vertical-align: top;
}

.persons-table th {
  background: #232735;
  color: #a5b4fc;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  font-size: 0.75rem;
  font-weight: 600;
}

.persons-table tbody tr:last-child td {
  border-bottom: none;
}

.persons-table tbody tr:hover,
.persons-table tbody tr.is-expanded {
  background: #232735;
}

.persons-table tbody tr.detail-row,
.persons-table tbody tr.detail-row:hover {
  background: #1a1d27;
}

.detail {
  display: flex;
  flex-direction: column;
  gap: 20px;
  padding: 4px 0 8px 22px;
}

.detail-actions {
  display: flex;
  gap: 6px;
  margin-bottom: -8px;
}

.name-toggle {
  display: inline-flex;
  align-items: baseline;
  gap: 6px;
  background: none;
  border: none;
  padding: 0;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.name-toggle:hover .full-name { color: #a5b4fc; }

.chevron {
  color: #94a3b8;
  width: 10px;
  font-size: 0.75rem;
}

.block-title {
  font-size: 0.75rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: #a5b4fc;
  font-weight: 600;
  margin: 0 0 8px;
}

.block-title.danger { color: #f87171; }

.confirm {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  font-size: 0.8rem;
  padding: 6px 8px;
  border-radius: 6px;
  background: rgba(153, 27, 27, 0.25);
  border: 1px solid #ef4444;
  color: #fecaca;
}


.full-name {
  font-weight: 600;
  color: #f1f5f9;
}

.physical {
  display: block;
  margin: 3px 0 0 16px;
  color: #94a3b8;
  font-size: 0.75rem;
  line-height: 1.3;
}

.chip {
  display: inline-block;
  padding: 2px 8px;
  border-radius: 12px;
  background: #312e81;
  color: #c7d2fe;
  font-size: 0.75rem;
  margin: 2px 4px 2px 0;
}

.chip.mono {
  background: #1e40af;
  color: #bfdbfe;
  font-family: 'SF Mono', Menlo, monospace;
}

.mono { font-family: 'SF Mono', Menlo, monospace; font-size: 0.8rem; }

.empty { color: #64748b; font-style: italic; }
.empty-row {
  text-align: center;
  color: #94a3b8;
  font-style: italic;
  padding: 24px !important;
}


.btn {
  padding: 8px 14px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.85rem;
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  text-decoration: none;
}

.btn.primary { background: #6366f1; color: white; }
.btn.primary:hover { background: #4f46e5; }
.btn-icon { font-size: 0.95rem; line-height: 1; }
.btn.small { padding: 4px 10px; font-size: 0.8rem; }
.btn.ghost { background: #232735; color: #e2e8f0; border-color: #2d3148; }
.btn.ghost:hover:not(:disabled) { background: #2d3148; }
.btn:disabled { opacity: 0.5; cursor: not-allowed; }
.btn.danger { background: #dc2626; color: white; border-color: #b91c1c; }
.btn.danger:hover:not(:disabled) { background: #b91c1c; }
</style>
