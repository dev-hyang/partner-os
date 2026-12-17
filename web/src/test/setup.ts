import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach, vi } from 'vitest';
import { resetAntiforgery } from '../api/client';

afterEach(() => {
  cleanup();
  resetAntiforgery();
  vi.restoreAllMocks();
});
