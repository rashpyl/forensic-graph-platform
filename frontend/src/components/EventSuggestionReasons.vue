<script setup lang="ts">
import type { SuggestionFactorDto } from '@/types/api'

/**
 * Why two events are suggested as related: the model's strongest reasons, each marked
 * as speaking for (+) or against (−) a link, and the rare words both descriptions share.
 * Used in the event panel and in the graph's predicted-link tooltip.
 */
defineProps<{
  probability: number
  factors: SuggestionFactorDto[]
  sharedWords: string[]
}>()
</script>

<template>
  <div class="reasons">
    <ul class="factors">
      <li v-for="f in factors" :key="f.factor" :class="f.effect >= 0 ? 'for' : 'against'">
        <span class="sign" :title="f.effect >= 0 ? 'Speaks for a link' : 'Speaks against a link'">
          {{ f.effect >= 0 ? '+' : '−' }}
        </span>
        {{ f.text }}
      </li>
    </ul>
    <p v-if="sharedWords.length" class="words">
      Shared rare words:
      <span v-for="w in sharedWords" :key="w" class="word">{{ w }}</span>
    </p>
    <p
      class="estimate"
      title="The model's estimate on the data it was trained on. On generated test data, about 2 in 10 suggestions estimated at 30–50 % and 7 in 10 estimated above 90 % were correct, so read it as a ranking, not as a certainty."
    >
      Model estimate {{ Math.round(probability * 100) }} %
    </p>
  </div>
</template>

<style scoped>
.reasons {
  display: flex;
  flex-direction: column;
  gap: 4px;
  font-size: 0.8rem;
  color: #cbd5e1;
}

.factors {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.sign {
  display: inline-block;
  width: 14px;
  font-weight: 700;
}

.for .sign { color: #86efac; }
.against { color: #94a3b8; }
.against .sign { color: #fca5a5; }

.words { margin: 0; color: #94a3b8; }

.word {
  display: inline-block;
  margin: 0 0 0 4px;
  padding: 0 6px;
  border-radius: 8px;
  background: #2d3148;
  color: #e2e8f0;
  font-family: ui-monospace, monospace;
  font-size: 0.75rem;
}

.estimate { margin: 2px 0 0; color: #94a3b8; font-size: 0.75rem; }
</style>
