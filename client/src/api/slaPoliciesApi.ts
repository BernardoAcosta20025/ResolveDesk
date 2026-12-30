import type { SlaPolicyDto } from '../types/tickets';
import { httpClient } from './httpClient';

export const slaPoliciesApi = {
  async getSlaPolicies(): Promise<SlaPolicyDto[]> {
    const { data } = await httpClient.get<SlaPolicyDto[]>('/api/sla-policies');
    return data;
  },
};
