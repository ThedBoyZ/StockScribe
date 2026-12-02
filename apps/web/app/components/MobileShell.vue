<script setup lang="ts">
// Mobile shell from the M-series designs: slate top bar + bottom tab bar. On desktop it stays phone-width.
const props = defineProps<{ title?: string; back?: string; active: 'home' | 'receiving' | 'pr' | 'stock' }>()

const auth = useAuthStore()
const menuOpen = ref(false)

const tabs = [
  { key: 'home', label: 'หน้าแรก', icon: 'home', to: '/' },
  { key: 'receiving', label: 'รับของ', icon: 'inventory_2', to: '/receiving' },
  { key: 'pr', label: 'ขอซื้อ', icon: 'add_shopping_cart', slice: 5 },
  { key: 'stock', label: 'สต็อก', icon: 'warehouse', slice: 4 },
] as const

async function logout() {
  await auth.logout().catch(() => {})
  await navigateTo('/login')
}
</script>

<template>
  <div class="mx-auto flex min-h-dvh w-full max-w-md flex-col bg-canvas shadow-[0_0_0_1px_rgba(0,0,0,0.03)]">
    <header class="sticky top-0 z-30 flex items-center gap-3 bg-slate px-4 py-3 text-surface">
      <NuxtLink v-if="props.back" :to="props.back" class="flex size-11 items-center justify-center rounded bg-surface/10 hover:bg-surface/20" aria-label="ย้อนกลับ">
        <AppIcon name="arrow_back_ios_new" :size="20" />
      </NuxtLink>
      <span class="flex size-10 items-center justify-center rounded bg-primary"><AppIcon name="eco" :size="22" /></span>
      <div class="min-w-0 flex-1">
        <p class="truncate font-display text-title-md">StockScribe<template v-if="props.title"> · {{ props.title }}</template></p>
        <p class="text-label-sm text-surface/70">Multi-branch Retail OS</p>
      </div>
      <div class="relative">
        <button type="button" class="flex size-10 items-center justify-center rounded-full bg-lilac-tint text-primary" aria-label="บัญชีผู้ใช้" :aria-expanded="menuOpen" @click="menuOpen = !menuOpen">
          <AppIcon name="person" :size="20" />
        </button>
        <div v-if="menuOpen && auth.me" class="absolute right-0 mt-2 w-56 rounded-lg bg-surface p-2 text-ink shadow-dropdown">
          <p class="px-3 py-2 text-body-sm text-muted">{{ auth.me.name }} · {{ ROLE_LABEL[auth.me.role] }}</p>
          <button type="button" class="flex min-h-11 w-full items-center gap-2 rounded px-3 text-body-md hover:bg-row-hover" @click="logout">
            <AppIcon name="switch_account" /> เปลี่ยนผู้ใช้
          </button>
        </div>
      </div>
    </header>

    <main class="flex-1 px-4 pb-28 pt-4">
      <slot />
    </main>

    <slot name="footer" />

    <nav class="fixed inset-x-0 bottom-0 z-20 mx-auto flex max-w-md justify-around border-t border-hairline bg-surface/95 px-2 pb-[max(env(safe-area-inset-bottom),0.5rem)] pt-2 backdrop-blur" aria-label="เมนูหลัก">
      <template v-for="tab in tabs" :key="tab.key">
        <NuxtLink
          v-if="'to' in tab"
          :to="tab.to"
          :aria-current="props.active === tab.key ? 'page' : undefined"
          class="flex min-h-11 min-w-16 flex-col items-center gap-0.5 rounded-full px-3 py-1 text-label-sm"
          :class="props.active === tab.key ? 'bg-lilac-tint text-primary' : 'text-muted'"
        >
          <AppIcon :name="tab.icon" :size="22" :filled="props.active === tab.key" />
          {{ tab.label }}
        </NuxtLink>
        <span
          v-else
          :title="`เร็วๆ นี้ · Slice ${tab.slice}`"
          class="flex min-h-11 min-w-16 flex-col items-center gap-0.5 px-3 py-1 text-label-sm text-muted/60"
        >
          <AppIcon :name="tab.icon" :size="22" />
          {{ tab.label }}
        </span>
      </template>
    </nav>
  </div>
</template>
