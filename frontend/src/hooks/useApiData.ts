import { useCallback, useEffect, useRef, useState } from 'react';

export function useApiData<T>(loader: () => Promise<T>, refreshMs = 0) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [updatedAt, setUpdatedAt] = useState<Date | null>(null);
  const sequence = useRef(0);

  const load = useCallback(async (initial = false) => {
    const current = ++sequence.current;
    if (initial) setLoading(true);
    else setRefreshing(true);
    try {
      const result = await loader();
      if (current !== sequence.current) return;
      setData(result);
      setError(null);
      setUpdatedAt(new Date());
    } catch (reason) {
      if (current === sequence.current) setError(reason);
    } finally {
      if (current === sequence.current) {
        setLoading(false);
        setRefreshing(false);
      }
    }
  }, [loader]);

  useEffect(() => {
    void load(true);
    return () => { sequence.current += 1; };
  }, [load]);

  useEffect(() => {
    if (!refreshMs) return;
    const interval = window.setInterval(() => {
      if (document.visibilityState === 'visible') void load();
    }, refreshMs);
    const onVisible = () => {
      if (document.visibilityState === 'visible') void load();
    };
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      window.clearInterval(interval);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [load, refreshMs]);

  const reload = useCallback(() => load(false), [load]);
  return { data, error, loading, refreshing, updatedAt, reload };
}
