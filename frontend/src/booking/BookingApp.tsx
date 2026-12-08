import { useQuery } from '@tanstack/react-query'
import { NetworkError } from '../api/client'
import { getShop } from '../api/publicApi'
import { useApp } from '../shared/appContext'
import { useTexts } from '../shared/i18n'

// Part 1: proves the whole chain works (MVC page -> data attributes -> React -> API -> screen).
// The real step-by-step flow replaces the body in Part 2.

export function BookingApp() {
  const { api, config } = useApp()
  const { t, pick } = useTexts()

  // useQuery fetches once, caches the result under the key, and re-renders this component when the
  // state changes (pending -> success / error). The key identifies the data: another component asking
  // for ['shop', slug] gets the cached copy instead of a second request.
  const shop = useQuery({
    queryKey: ['shop', config.shopSlug],
    queryFn: ({ signal }) => getShop(api, config.shopSlug, signal),
  })

  if (shop.isPending) {
    return (
      <p className="bb-status" role="status">
        {t('loading.shop')}
      </p>
    )
  }

  if (shop.isError) {
    return (
      <div className="bb-status" role="alert">
        <p>{shop.error instanceof NetworkError ? t('error.network') : t('error.generic')}</p>
        <button type="button" className="bb-button bb-button--ghost" onClick={() => void shop.refetch()}>
          {t('button.retry')}
        </button>
      </div>
    )
  }

  return (
    <section aria-labelledby="bb-step-title">
      <h2 id="bb-step-title" className="bb-title">
        {t('step.department.title')}
      </h2>
      <ul className="bb-list">
        {shop.data.departments.map((department) => (
          <li key={department.id}>{pick(department.name, department.nameEn)}</li>
        ))}
      </ul>
    </section>
  )
}
