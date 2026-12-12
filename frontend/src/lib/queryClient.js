import { useContext } from 'react';
import {
  QueryClient,
  QueryClientContext,
  useMutation,
  useQuery,
} from '@tanstack/react-query';

const IS_TEST_ENV = import.meta.env?.MODE === 'test';

export function createAppQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        gcTime: 300_000,
        retry: IS_TEST_ENV ? false : 1,
        refetchOnWindowFocus: false,
      },
    },
  });
}

// Fallback singleton dùng khi test render trực tiếp component con bên ngoài <App />.
export const fallbackQueryClient = createAppQueryClient();

export function useAppQueryClient() {
  return useContext(QueryClientContext) ?? fallbackQueryClient;
}

export function useAppQuery(options) {
  const qc = useAppQueryClient();
  return useQuery(options, qc);
}

export function useAppMutation(options) {
  const qc = useAppQueryClient();
  return useMutation(options, qc);
}
