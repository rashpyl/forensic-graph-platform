<script setup lang="ts">
import { computed } from 'vue'

import { labelForAssociationType } from '@/composables/useAssociationType'
import type { LinkSuggestionDto, PersonLinkDto } from '@/types/api'

/**
 * Why a person is suggested as an associate: the common contacts and how each of
 * the two persons is connected to them, and events the two persons offended in
 * together. Used in the person's row and in the graph's predicted-link tooltip,
 * so the analyst always sees the same reasons the score is made of.
 */
const props = defineProps<{
  suggestion: LinkSuggestionDto
  /** The person the suggestion is for. */
  personName: string
}>()

function plural(n: number, word: string): string {
  return `${n} ${word}${n === 1 ? '' : 's'}`
}

function describe(link: PersonLinkDto): string {
  const parts: string[] = []
  if (link.associationType) parts.push(`${labelForAssociationType(link.associationType).toLowerCase()} (recorded)`)
  if (link.sharedOffenceEvents > 0) parts.push(`offended together in ${plural(link.sharedOffenceEvents, 'event')}`)
  return parts.join(', ')
}

const more = computed(() => props.suggestion.commonContactCount - props.suggestion.commonContacts.length)
</script>

<template>
  <div class="explanation">
    <p v-if="suggestion.sharedOffenceEvents > 0" class="line">
      Offended together in {{ plural(suggestion.sharedOffenceEvents, 'event') }} as suspects or
      perpetrators; no association recorded.
    </p>
    <template v-if="suggestion.commonContactCount > 0">
      <p class="line">{{ plural(suggestion.commonContactCount, 'common contact') }}:</p>
      <ul class="contacts">
        <li v-for="c in suggestion.commonContacts" :key="c.personId">
          <strong>{{ c.personName }}</strong>
          — {{ personName }}: {{ describe(c.toPerson) }}; {{ suggestion.personName }}: {{ describe(c.toSuggested) }}
        </li>
        <li v-if="more > 0" class="muted">and {{ more }} more</li>
      </ul>
    </template>
    <p
      class="score"
      title="Adamic–Adar: each common contact adds 1 / ln(number of their contacts), so a contact who knows few persons counts more than one who knows many."
    >
      Score {{ suggestion.score.toFixed(2) }}
    </p>
  </div>
</template>

<style scoped>
.explanation {
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-size: 0.8rem;
  color: #cbd5e1;
}

.line { margin: 0; }

.contacts {
  margin: 0;
  padding-left: 18px;
}

.contacts strong { color: #e2e8f0; font-weight: 600; }

.muted { color: #94a3b8; }

.score {
  margin: 2px 0 0;
  color: #94a3b8;
  font-size: 0.75rem;
}
</style>
