import { useEffect, useState } from 'react'

// Valor que se actualiza solo cuando deja de cambiar durante `delay` ms. Usa valores primitivos (o JSON) para que
// un objeto nuevo con el mismo contenido no reinicie la espera en cada render.
export function useDebouncedValue<T extends string | number | boolean>(
  value: T,
  delay: number,
): T {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay)
    return () => clearTimeout(timer)
  }, [value, delay])
  return debounced
}
