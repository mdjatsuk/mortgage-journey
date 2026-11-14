<script setup lang="ts">
const apiBase = 'http://localhost:5044';
const token = useState<string | null>('mortgage-token', () => null);
const user = useState<any | null>('mortgage-user', () => null);
const app = useState<any | null>('mortgage-application', () => null);
const offers = useState<any[]>('mortgage-offers', () => []);
const review = useState<any | null>('mortgage-review', () => null);
const authUserId = ref('test-user-a');
const isBusy = ref(false);
const error = ref<string | null>(null);
const info = ref<string | null>(null);

const personalInfo = reactive({
  firstName: '',
  lastName: '',
  birthDate: '',
  email: '',
  phone: '',
  maritalStatus: 'single',
  dependants: 0,
});

const employmentInfo = reactive({
  employmentType: 'Employed',
  monthlyNetIncome: 3500,
  otherMonthlyIncome: 0,
});

const financialInfo = reactive({
  existingLoanPayments: 200,
  creditCardLimits: 1500,
});

const propertyInfo = reactive({
  propertyType: 'Apartment',
  location: 'Tallinn',
  propertyPrice: 270000,
  downPayment: 54000,
  loanPeriodYears: 25,
});

function setError(message: string | null) {
  error.value = message;
}

function setInfo(message: string | null) {
  info.value = message;
}

async function apiFetch<T>(path: string, init: RequestInit = {}) {
  const headers = new Headers(init.headers ?? {});
  if (!headers.has('Content-Type') && init.body && !(init.body instanceof FormData)) {
    headers.set('Content-Type', 'application/json');
  }
  if (token.value) {
    headers.set('Authorization', `Bearer ${token.value}`);
  }

  const response = await fetch(`${apiBase}${path}`, {
    ...init,
    headers,
  });

  const text = await response.text();
  const payload = text ? JSON.parse(text) : null;

  if (!response.ok) {
    const message = payload?.message || 'Request failed.';
    throw new Error(message);
  }

  return payload as T;
}

async function login() {
  isBusy.value = true;
  setError(null);
  setInfo('Signing in with the mock Smart-ID flow…');

  try {
    const challenge = await apiFetch<any>('/api/auth/mock-smart-id/start', {
      method: 'POST',
      body: JSON.stringify({ userId: authUserId.value }),
    });

    const tokenResult = await apiFetch<any>('/api/auth/mock-smart-id/confirm', {
      method: 'POST',
      body: JSON.stringify({ challengeId: challenge.challengeId }),
    });

    token.value = tokenResult.accessToken;
    const me = await apiFetch<any>('/api/auth/me');
    user.value = me;
    setInfo(`Welcome, ${me.displayName}.`);

    if (!app.value) {
      await createApplication();
    }
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Login failed.');
  } finally {
    isBusy.value = false;
  }
}

async function createApplication() {
  if (!token.value) {
    setError('Please log in first.');
    return;
  }

  isBusy.value = true;
  setError(null);

  try {
    const response = await apiFetch<any>('/api/applications', { method: 'POST' });
    app.value = response;
    await refreshApplication();
    setInfo('New application created.');
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Could not create application.');
  } finally {
    isBusy.value = false;
  }
}

async function refreshApplication() {
  if (!app.value?.id) return;

  const response = await apiFetch<any>(`/api/applications/${app.value.id}`);
  app.value = response;
  const currentOffers = await apiFetch<any[]>(`/api/applications/${app.value.id}/offers`).catch(() => []);
  offers.value = currentOffers;
  review.value = await apiFetch<any>(`/api/applications/${app.value.id}/review`).catch(() => null);
}

function mapSectionData() {
  return {
    personalInfo: {
      firstName: personalInfo.firstName || null,
      lastName: personalInfo.lastName || null,
      birthDate: personalInfo.birthDate || null,
      email: personalInfo.email || null,
      phone: personalInfo.phone || null,
      maritalStatus: personalInfo.maritalStatus || null,
      dependants: Number(personalInfo.dependants) || 0,
    },
    employmentInfo: {
      employmentType: employmentInfo.employmentType || null,
      monthlyNetIncome: Number(employmentInfo.monthlyNetIncome) || 0,
      otherMonthlyIncome: Number(employmentInfo.otherMonthlyIncome) || 0,
    },
    financialInfo: {
      existingLoanPayments: Number(financialInfo.existingLoanPayments) || 0,
      creditCardLimits: Number(financialInfo.creditCardLimits) || 0,
    },
    propertyInfo: {
      propertyType: propertyInfo.propertyType || null,
      location: propertyInfo.location || null,
      propertyPrice: Number(propertyInfo.propertyPrice) || 0,
      downPayment: Number(propertyInfo.downPayment) || 0,
    },
  };
}

async function saveSection(section: 'personal-info' | 'employment' | 'financial-info' | 'property') {
  if (!app.value?.id) {
    setError('Create an application first.');
    return;
  }

  isBusy.value = true;
  setError(null);

  try {
    let payload: Record<string, unknown> = {};

    if (section === 'personal-info') payload = mapSectionData().personalInfo;
    if (section === 'employment') payload = mapSectionData().employmentInfo;
    if (section === 'financial-info') payload = mapSectionData().financialInfo;
    if (section === 'property') {
      payload = mapSectionData().propertyInfo;
      payload.loanPeriodYears = Number(propertyInfo.loanPeriodYears) || 0;
    }

    const response = await apiFetch<any>(`/api/applications/${app.value.id}/${section}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    });

    app.value = response;
    setInfo(`${section.replace('-', ' ')} saved.`);
    await refreshOffers();
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Unable to save section.');
  } finally {
    isBusy.value = false;
  }
}

async function refreshOffers() {
  if (!app.value?.id) return;

  try {
    const nextOffers = await apiFetch<any[]>(`/api/applications/${app.value.id}/offers`);
    offers.value = nextOffers;
  } catch {
    offers.value = [];
  }

  try {
    review.value = await apiFetch<any>(`/api/applications/${app.value.id}/review`);
  } catch {
    review.value = null;
  }
}

async function generateOffers() {
  if (!app.value?.id) {
    setError('Create an application first.');
    return;
  }

  isBusy.value = true;
  setError(null);

  try {
    const result = await apiFetch<any>(`/api/applications/${app.value.id}/offers`, { method: 'POST' });
    offers.value = result;
    setInfo('Mortgage offers generated successfully.');
    review.value = await apiFetch<any>(`/api/applications/${app.value.id}/review`);
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Offer generation failed.');
  } finally {
    isBusy.value = false;
  }
}

async function selectOffer(offerId: string) {
  if (!app.value?.id) return;

  try {
    const updated = await apiFetch<any>(`/api/applications/${app.value.id}/selected-offer`, {
      method: 'PUT',
      body: JSON.stringify({ offerId }),
    });
    app.value = updated;
    review.value = await apiFetch<any>(`/api/applications/${app.value.id}/review`);
    setInfo('Offer selected.');
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Unable to select offer.');
  }
}

async function submitApplication() {
  if (!app.value?.id) return;

  isBusy.value = true;
  setError(null);

  try {
    const result = await apiFetch<any>(`/api/applications/${app.value.id}/submit`, {
      method: 'POST',
      body: JSON.stringify({ confirmed: true, acknowledgeDocumentWarnings: true }),
    });
    app.value = await apiFetch<any>(`/api/applications/${app.value.id}`);
    review.value = await apiFetch<any>(`/api/applications/${app.value.id}/review`);
    setInfo(`Submitted successfully. Reference: ${result?.submittedAt ?? 'complete'}`);
  } catch (err) {
    setError(err instanceof Error ? err.message : 'Submission failed.');
  } finally {
    isBusy.value = false;
  }
}

onMounted(() => {
  const savedToken = localStorage.getItem('mortgage-token');
  if (savedToken) {
    token.value = savedToken;
    login().catch(() => {
      localStorage.removeItem('mortgage-token');
      token.value = null;
    });
  }
});

watch(token, (value) => {
  if (value) {
    localStorage.setItem('mortgage-token', value);
  } else {
    localStorage.removeItem('mortgage-token');
  }
});

const statusLabel = computed(() => app.value?.status ?? 'Not started');
const applicationId = computed(() => app.value?.id ?? '—');
</script>

<template>
  <div class="page-shell">
    <header class="topbar">
      <div>
        <p class="eyebrow">SEB Mortgage Journey</p>
        <h1>Mortgage comparison</h1>
      </div>
      <div class="auth-box">
        <label>Mock user</label>
        <div class="auth-row">
          <select v-model="authUserId">
            <option value="test-user-a">Test User A</option>
            <option value="test-user-b">Test User B</option>
          </select>
          <button class="primary" @click="login" :disabled="isBusy">{{ token ? 'Re-login' : 'Login' }}</button>
        </div>
      </div>
    </header>

    <main class="layout">
      <aside class="panel summary-panel">
        <div class="badge-row">
          <span class="badge">{{ statusLabel }}</span>
          <span class="badge secondary">{{ applicationId }}</span>
        </div>

        <div class="stat-grid">
          <div>
            <small>Current step</small>
            <strong>{{ app?.currentStep ?? 'Not started' }}</strong>
          </div>
          <div>
            <small>Completion</small>
            <strong>{{ app?.completionPercentage ?? 0 }}%</strong>
          </div>
        </div>

        <button class="primary full" @click="createApplication" :disabled="!token || isBusy">
          Create application
        </button>

        <div v-if="info" class="notice info">{{ info }}</div>
        <div v-if="error" class="notice error">{{ error }}</div>

        <div class="mini-card" v-if="user">
          <small>Authenticated user</small>
          <strong>{{ user.displayName }}</strong>
          <span>{{ user.userId }}</span>
        </div>
      </aside>

      <section class="content">
        <div class="panel" v-if="app">
          <h2>Application details</h2>
          <div class="section-grid">
            <div class="input-group">
              <label>First name</label>
              <input v-model="personalInfo.firstName" placeholder="Jane" />
            </div>
            <div class="input-group">
              <label>Last name</label>
              <input v-model="personalInfo.lastName" placeholder="Doe" />
            </div>
            <div class="input-group">
              <label>Birth date</label>
              <input v-model="personalInfo.birthDate" type="date" />
            </div>
            <div class="input-group">
              <label>Email</label>
              <input v-model="personalInfo.email" type="email" placeholder="jane@example.com" />
            </div>
            <div class="input-group">
              <label>Phone</label>
              <input v-model="personalInfo.phone" placeholder="55512345" />
            </div>
            <div class="input-group">
              <label>Marital status</label>
              <select v-model="personalInfo.maritalStatus">
                <option value="single">Single</option>
                <option value="married">Married</option>
                <option value="cohabiting">Cohabiting</option>
              </select>
            </div>
            <div class="input-group">
              <label>Dependants</label>
              <input v-model.number="personalInfo.dependants" type="number" min="0" />
            </div>
          </div>
          <div class="action-row">
            <button class="primary" @click="saveSection('personal-info')" :disabled="isBusy">Save personal info</button>
          </div>
        </div>

        <div class="panel" v-if="app">
          <h2>Income and finances</h2>
          <div class="section-grid">
            <div class="input-group">
              <label>Employment type</label>
              <select v-model="employmentInfo.employmentType">
                <option value="Employed">Employed</option>
                <option value="SelfEmployed">Self employed</option>
                <option value="Unemployed">Unemployed</option>
              </select>
            </div>
            <div class="input-group">
              <label>Monthly net income</label>
              <input v-model.number="employmentInfo.monthlyNetIncome" type="number" />
            </div>
            <div class="input-group">
              <label>Other monthly income</label>
              <input v-model.number="employmentInfo.otherMonthlyIncome" type="number" />
            </div>
            <div class="input-group">
              <label>Existing loan payments</label>
              <input v-model.number="financialInfo.existingLoanPayments" type="number" />
            </div>
            <div class="input-group">
              <label>Credit card limits</label>
              <input v-model.number="financialInfo.creditCardLimits" type="number" />
            </div>
          </div>
          <div class="action-row">
            <button class="primary" @click="saveSection('employment')" :disabled="isBusy">Save employment</button>
            <button class="primary" @click="saveSection('financial-info')" :disabled="isBusy">Save financials</button>
          </div>
        </div>

        <div class="panel" v-if="app">
          <h2>Property</h2>
          <div class="section-grid">
            <div class="input-group">
              <label>Property type</label>
              <select v-model="propertyInfo.propertyType">
                <option value="Apartment">Apartment</option>
                <option value="House">House</option>
                <option value="Townhouse">Townhouse</option>
              </select>
            </div>
            <div class="input-group">
              <label>Location</label>
              <input v-model="propertyInfo.location" placeholder="Tallinn" />
            </div>
            <div class="input-group">
              <label>Property price</label>
              <input v-model.number="propertyInfo.propertyPrice" type="number" />
            </div>
            <div class="input-group">
              <label>Down payment</label>
              <input v-model.number="propertyInfo.downPayment" type="number" />
            </div>
            <div class="input-group">
              <label>Loan period years</label>
              <input v-model.number="propertyInfo.loanPeriodYears" type="number" min="1" max="35" />
            </div>
          </div>
          <div class="action-row">
            <button class="primary" @click="saveSection('property')" :disabled="isBusy">Save property</button>
          </div>
        </div>

        <div class="panel" v-if="app">
          <div class="action-row split">
            <h2>Offer generation</h2>
            <button class="primary" @click="generateOffers" :disabled="isBusy">Generate offers</button>
          </div>

          <div v-if="offers.length" class="offers-grid">
            <article v-for="offer in offers" :key="offer.id" class="offer-card">
              <div class="offer-header">
                <strong>{{ offer.bankName }}</strong>
                <span>{{ offer.loanPeriodYears }} years</span>
              </div>
              <div class="offer-metrics">
                <div>
                  <small>Monthly payment</small>
                  <strong>€{{ offer.monthlyPayment }}</strong>
                </div>
                <div>
                  <small>Interest rate</small>
                  <strong>{{ offer.interestRate }}%</strong>
                </div>
                <div>
                  <small>Total interest</small>
                  <strong>€{{ offer.totalInterest }}</strong>
                </div>
              </div>
              <button class="secondary" @click="selectOffer(offer.id)" :disabled="isBusy">Select</button>
            </article>
          </div>
          <p v-else class="empty-state">No offers yet. Complete the application and generate a simulated offer set.</p>
        </div>

        <div class="panel" v-if="review">
          <h2>Application review</h2>
          <div class="review-grid">
            <div>
              <small>Status</small>
              <strong>{{ review.status }}</strong>
            </div>
            <div>
              <small>Can submit</small>
              <strong>{{ review.canSubmit ? 'Yes' : 'No' }}</strong>
            </div>
          </div>
          <ul v-if="review.blockingIssues?.length" class="issue-list">
            <li v-for="issue in review.blockingIssues" :key="`${issue.code}-${issue.field}`">
              {{ issue.message }}
            </li>
          </ul>
          <ul v-if="review.warnings?.length" class="issue-list warning-list">
            <li v-for="warning in review.warnings" :key="warning">{{ warning }}</li>
          </ul>
          <div class="action-row">
            <button class="primary" @click="submitApplication" :disabled="isBusy || !review.canSubmit">Submit application</button>
          </div>
        </div>
      </section>
    </main>
  </div>
</template>

<style scoped>
:global(body) {
  margin: 0;
  font-family: Inter, 'Segoe UI', sans-serif;
  background: #f3f5fb;
  color: #122033;
}

button,
input,
select {
  font: inherit;
}

.page-shell {
  min-height: 100vh;
  padding: 32px 24px 48px;
}

.topbar {
  max-width: 1280px;
  margin: 0 auto 24px;
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 24px;
}

.eyebrow {
  margin: 0;
  font-size: 12px;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: #4a5d7a;
}

h1 {
  margin: 6px 0 0;
  font-size: clamp(2rem, 2vw + 1.1rem, 3rem);
}

.layout {
  max-width: 1280px;
  margin: 0 auto;
  display: grid;
  grid-template-columns: 300px minmax(0, 1fr);
  gap: 24px;
}

.panel {
  background: #fff;
  border: 1px solid rgba(18, 32, 51, 0.08);
  border-radius: 20px;
  box-shadow: 0 12px 30px rgba(19, 34, 58, 0.06);
  padding: 20px;
}

.summary-panel {
  position: sticky;
  top: 16px;
  height: fit-content;
}

.badge-row,
.stat-grid,
.action-row,
.offer-header,
.offer-metrics,
.review-grid {
  display: flex;
  gap: 12px;
}

.badge-row,
.action-row {
  justify-content: space-between;
  align-items: center;
}

.badge {
  display: inline-flex;
  align-items: center;
  padding: 8px 12px;
  border-radius: 999px;
  background: #eaf3ff;
  color: #0c4db7;
  font-weight: 700;
  font-size: 12px;
}

.badge.secondary {
  background: #edf3f8;
  color: #20314b;
}

.stat-grid {
  margin-top: 20px;
}

.stat-grid > div {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 8px;
  background: #f6f8fc;
  border-radius: 14px;
  padding: 12px;
}

small {
  color: #5d6d87;
  font-size: 11px;
  text-transform: uppercase;
  letter-spacing: 0.05em;
}

strong {
  font-size: 1.1rem;
}

.primary,
.secondary {
  border: none;
  border-radius: 12px;
  padding: 10px 14px;
  cursor: pointer;
  font-weight: 600;
}

.primary {
  background: #0f6fff;
  color: white;
}

.secondary {
  background: #e9f0ff;
  color: #0a3c9d;
}

.full {
  width: 100%;
  margin-top: 20px;
}

.notice {
  margin-top: 18px;
  border-radius: 12px;
  padding: 12px 14px;
  font-size: 14px;
}

.notice.info {
  background: #edf7ee;
  color: #18613d;
}

.notice.error {
  background: #ffeaea;
  color: #9a2330;
}

.auth-box {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-width: 240px;
}

.auth-row {
  display: flex;
  gap: 8px;
}

select,
input {
  width: 100%;
  padding: 11px 12px;
  border-radius: 10px;
  border: 1px solid #dfe6f0;
  background: #f9fbff;
  box-sizing: border-box;
}

.content {
  display: flex;
  flex-direction: column;
  gap: 20px;
}

.section-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
  margin-top: 12px;
}

.input-group {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

label {
  font-size: 0.8rem;
  color: #45607d;
}

h2 {
  margin: 0;
}

.mini-card {
  margin-top: 18px;
  background: #f6f8fc;
  border-radius: 15px;
  padding: 14px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.offers-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
  gap: 16px;
  margin-top: 18px;
}

.offer-card {
  border: 1px solid #e3eaf3;
  border-radius: 16px;
  padding: 16px;
  background: linear-gradient(180deg, #fafcff 0%, #f4f7ff 100%);
}

.offer-header {
  justify-content: space-between;
  align-items: center;
  margin-bottom: 12px;
}

.offer-metrics {
  flex-direction: column;
  margin-bottom: 14px;
}

.offer-metrics > div {
  display: flex;
  justify-content: space-between;
  align-items: center;
}

.empty-state {
  color: #4a5d7a;
  margin-top: 14px;
}

.issue-list {
  margin: 16px 0 0;
  padding-left: 20px;
  color: #1d3150;
}

.warning-list {
  color: #8d4c00;
}

.review-grid {
  justify-content: space-between;
  margin-top: 10px;
}

.split {
  margin-bottom: 10px;
}

button:disabled {
  cursor: not-allowed;
  opacity: 0.7;
}

@media (max-width: 980px) {
  .layout {
    grid-template-columns: 1fr;
  }

  .summary-panel {
    position: static;
  }
}

@media (max-width: 720px) {
  .section-grid {
    grid-template-columns: 1fr;
  }

  .topbar {
    flex-direction: column;
    align-items: flex-start;
  }
}
</style>
