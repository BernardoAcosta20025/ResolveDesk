import type { CategoryDto } from '../types/tickets';
import { httpClient } from './httpClient';

export const categoriesApi = {
  async getCategories(includeInactive = false): Promise<CategoryDto[]> {
    const { data } = await httpClient.get<CategoryDto[]>('/api/categories', {
      params: includeInactive ? { includeInactive: true } : undefined,
    });
    return data;
  },
};
