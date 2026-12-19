import { api } from '../../shared/api';

export interface MileageTrip {
  id: string;
  date: string;
  purpose: string;
  miles: number;
  startOdometer?: number | null;
  endOdometer?: number | null;
  destination: string;
  startingPoint: string;
  vehicle: string;
  sourcePaperId: string | null;
  isPersonal: boolean;
}

export interface VehicleTotal {
  vehicle: string;
  businessMiles: number;
  totalMiles: number;
}

export interface MileageYear {
  year: number;
  trips: MileageTrip[];
  totalBusinessMiles: number;
  totalMiles: number;
  byVehicle: VehicleTotal[];
}

export const getMileage = (year?: number) =>
  api<MileageYear>(`/mileage${year ? `?year=${year}` : ''}`);

export const addTrip = (trip: {
  date: string;
  purpose: string;
  miles: number;
  startOdometer?: number;
  endOdometer?: number;
  destination: string;
  startingPoint: string;
  vehicle: string;
}) => api<{ id: string }>('/mileage', { method: 'POST', body: trip });
