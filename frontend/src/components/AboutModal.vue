<script setup lang="ts">
import { storeToRefs } from 'pinia'
import { useUiStore } from '@/stores/ui'

/**
 * "About" modal shown from the navbar. Purely informational — no server
 * interaction. The copy summarises the project scope so a first-time viewer
 * understands what this MVP is, without hunting through the README.
 */
const uiStore = useUiStore()
const { isAboutModalOpen } = storeToRefs(uiStore)

function close() {
  uiStore.closeAboutModal()
}
</script>

<template>
  <div v-if="isAboutModalOpen" class="dialog-backdrop" @click.self="close">
    <div class="dialog" role="dialog" aria-labelledby="about-title">
      <header class="dialog-header">
        <h2 id="about-title">About Forensic Graph Platform</h2>
        <button class="icon-btn" @click="close" aria-label="Close">✕</button>
      </header>

      <div class="dialog-body">
        <p>
          A web application for police analysts. It records events, persons and places, shows
          how they are connected on a map and in a graph, and suggests connections that have
          not been recorded.
        </p>

        <h3>What you can do</h3>
        <ul>
          <li><strong>Map:</strong> browse events, filter them by period and type, open an event for its details.</li>
          <li><strong>Persons:</strong> search persons, see their events and associations.</li>
          <li><strong>Graph:</strong> explore the connections of an event, person or place, find the shortest path between two of them.</li>
          <li><strong>Statistics:</strong> counts, trends, places with most events, most connected persons.</li>
          <li><strong>Case analysis:</strong> when and where the linked events of one case happened.</li>
          <li><strong>Predictions:</strong> possible associations between persons, possibly related events and the possible next event of a case.</li>
        </ul>
        <p>
          Predictions are hypotheses to check. They are never recorded unless an analyst
          confirms them. Viewers can read; analysts and administrators can also change data.
        </p>

        <h3>Stack</h3>
        <p>
          Vue 3, TypeScript, Pinia, Leaflet and Cytoscape.js; ASP.NET Core 9, EF Core and
          PostgreSQL; Python and scikit-learn for the predictions.
        </p>

        <p class="footer-note">
          Bachelor thesis <em>Graph-Based Analytical System for Supporting Police Investigations</em>,
          Faculty of Mathematics and Physics, Charles University. The demo data are synthetic.
        </p>
      </div>

      <footer class="dialog-footer">
        <button class="btn primary" @click="close">Got it</button>
      </footer>
    </div>
  </div>
</template>

<style scoped>
.dialog-backdrop {
  position: fixed;
  inset: 0;
  background: rgba(0, 0, 0, 0.55);
  display: flex;
  align-items: center;
  justify-content: center;
  z-index: 2000;
}

.dialog {
  width: min(560px, 92vw);
  max-height: 90vh;
  background: #1a1d27;
  border: 1px solid #2d3148;
  border-radius: 10px;
  box-shadow: 0 20px 60px rgba(0, 0, 0, 0.6);
  display: flex;
  flex-direction: column;
  color: #e2e8f0;
}

.dialog-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 16px 20px;
  border-bottom: 1px solid #2d3148;
}

.dialog-header h2 {
  font-size: 1rem;
  font-weight: 600;
  color: #a5b4fc;
  letter-spacing: 0.02em;
}

.icon-btn {
  background: transparent;
  border: none;
  color: #94a3b8;
  cursor: pointer;
  font-size: 1rem;
  padding: 4px 8px;
  border-radius: 4px;
}

.icon-btn:hover { background: #2d3148; color: #e2e8f0; }

.dialog-body {
  padding: 16px 20px;
  overflow-y: auto;
  font-size: 0.9rem;
  line-height: 1.5;
  color: #cbd5e1;
}

.dialog-body h3 {
  color: #a5b4fc;
  font-size: 0.8rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  margin: 14px 0 6px;
}

.dialog-body ul {
  margin: 4px 0 4px 20px;
  padding: 0;
}

.dialog-body li { margin-bottom: 4px; }

.footer-note {
  margin-top: 14px;
  color: #94a3b8;
  font-size: 0.8rem;
  font-style: italic;
}

.dialog-footer {
  padding: 12px 20px;
  border-top: 1px solid #2d3148;
  display: flex;
  justify-content: flex-end;
}

.btn {
  padding: 8px 14px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.85rem;
  cursor: pointer;
}

.btn.primary { background: #6366f1; color: white; }
.btn.primary:hover { background: #4f46e5; }
</style>
