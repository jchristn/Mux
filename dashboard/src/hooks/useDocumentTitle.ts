import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';

/** Set document.title to the page and product name, in the order and with the separator the locale's catalog uses. */
export function useDocumentTitle(page: string | null | undefined): void {
  const { t } = useTranslation();
  useEffect(() => {
    document.title = page ? t('common.documentTitle', { page, app: t('common.appName') }) : t('common.appName');
  }, [page, t]);
}
