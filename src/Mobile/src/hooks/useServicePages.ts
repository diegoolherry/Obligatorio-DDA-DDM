import { useCallback, useEffect, useRef, useState } from 'react';
import type { LocationResult, PaginaServiciosUbicacionDto } from '../contracts/location';
import { appendPage, firstPage, hasMore, servicePageSize } from '../services/Location/servicePages';
import type { ServicePages } from '../services/Location/servicePages';

export type ServicesState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'empty' }
  | { status: 'ready'; pages: ServicePages };

/** State of the request for the next page, shown at the end of the list. */
export type MoreState = { status: 'idle' } | { status: 'loading' } | { status: 'error'; message: string };

type LoadPage = (page: number, size: number) => Promise<LocationResult<PaginaServiciosUbicacionDto>>;

/**
 * Today's services, one page at a time: reload() starts again from page 1 and
 * loadMore() appends the next page when the FlatList reaches its end.
 */
export function useServicePages(loadPage: LoadPage, enabled: boolean) {
  const [services, setServices] = useState<ServicesState>({ status: 'loading' });
  const [more, setMore] = useState<MoreState>({ status: 'idle' });
  const mounted = useRef(true);
  // A reload discards late answers of earlier requests, including a pending next page.
  const counter = useRef(0);
  const loadingMore = useRef(false);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  const reload = useCallback(() => {
    const id = ++counter.current;
    loadingMore.current = false;
    setServices({ status: 'loading' });
    setMore({ status: 'idle' });
    void loadPage(1, servicePageSize).then(result => {
      if (!mounted.current || id !== counter.current) return;
      if (!result.ok) setServices({ status: 'error', message: result.message });
      else setServices(result.data.items.length === 0 ? { status: 'empty' } : { status: 'ready', pages: firstPage(result.data) });
    });
  }, [loadPage]);

  const loadMore = useCallback(() => {
    if (services.status !== 'ready' || !hasMore(services.pages) || loadingMore.current) return;
    const id = counter.current;
    const current = services.pages;
    loadingMore.current = true;
    setMore({ status: 'loading' });
    void loadPage(current.nextPage, servicePageSize).then(result => {
      if (!mounted.current || id !== counter.current) return;
      loadingMore.current = false;
      if (!result.ok) { setMore({ status: 'error', message: result.message }); return; }
      setMore({ status: 'idle' });
      setServices({ status: 'ready', pages: appendPage(current, result.data) });
    });
  }, [loadPage, services]);

  useEffect(() => {
    if (!enabled) return undefined;
    reload();
    return () => { counter.current++; };
  }, [enabled, reload]);

  return { services, more, reload, loadMore };
}
