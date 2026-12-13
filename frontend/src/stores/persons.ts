import { defineStore } from 'pinia'
import { ref } from 'vue'
import { personsApi } from '@/services/personsApi'
import type { PersonDto, PersonListItemDto, PersonWriteDto } from '@/types/api'

/**
 * Pinia store for the person feature. Kept intentionally minimal for the map
 * MVP: the store only exposes a fetch-all, an autocomplete search, and
 * create / update / delete calls. Persons are cross-cutting — victim in one
 * event, witness in another — so we do not tie the store lifetime to a
 * specific event.
 */
export const usePersonsStore = defineStore('persons', () => {
  const persons = ref<PersonDto[]>([])
  const isLoading = ref(false)
  const error = ref<string | null>(null)

  async function fetchAll(): Promise<void> {
    isLoading.value = true
    error.value = null
    try {
      const page = await personsApi.list({ pageSize: 200 })
      persons.value = page.items
    } catch (err) {
      error.value = err instanceof Error ? err.message : 'Failed to load persons.'
      throw err
    } finally {
      isLoading.value = false
    }
  }

  /** Loads one person into the list, e.g. for a link to someone beyond the first page. */
  async function fetchOne(id: string): Promise<PersonDto> {
    const person = await personsApi.get(id)
    const index = persons.value.findIndex((p) => p.id === id)
    if (index >= 0) persons.value.splice(index, 1, person)
    else persons.value.push(person)
    return person
  }

  /** Autocomplete: up to 20 matches, each with its event count and last event. */
  async function search(q: string): Promise<PersonListItemDto[]> {
    const page = await personsApi.list({ q, pageSize: 20 })
    return page.items
  }

  async function create(body: PersonWriteDto): Promise<PersonDto> {
    const created = await personsApi.create(body)
    persons.value.push(created)
    return created
  }

  /** PUT with the version in <paramref name="body"/>; a stale version is rejected with 409. */
  async function update(id: string, body: PersonWriteDto): Promise<PersonDto> {
    const updated = await personsApi.update(id, body)
    const index = persons.value.findIndex((p) => p.id === id)
    if (index >= 0) {
      persons.value.splice(index, 1, updated)
    }
    return updated
  }

  async function remove(id: string): Promise<void> {
    await personsApi.remove(id)
    persons.value = persons.value.filter((p) => p.id !== id)
  }

  /** Forgets everything loaded, e.g. on sign-out. */
  function reset(): void {
    persons.value = []
    error.value = null
  }

  return {
    persons,
    isLoading,
    error,
    fetchAll,
    fetchOne,
    search,
    create,
    update,
    remove,
    reset,
  }
})
