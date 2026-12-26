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
  tripType: TripType;
}

export type TripType = 'Business' | 'Commuting' | 'Personal';

export interface RateWindow {
  from: string;
  to: string;
  miles: number;
  rate: number;
  amount: number;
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
  windows: RateWindow[];
  mileageAmount: number;
}

export const getMileage = (year?: number) =>
  api<MileageYear>(`/mileage${year ? `?year=${year}` : ''}`);

// BG-197: the route shipped in BG-187. This is the call the log screen makes from a row.
export const deleteTrip = (id: string) => api<{ deleted: string }>(`/mileage/${id}`, { method: 'DELETE' });

// BG-146: change one trip, same fields as Add.
export const updateTrip = (id: string, trip: Parameters<typeof addTrip>[0]) =>
  api<{ updated: string }>(`/mileage/${id}`, { method: 'PUT', body: trip });

export const addTrip = (trip: {
  date: string;
  purpose: string;
  miles: number;
  startOdometer?: number;
  endOdometer?: number;
  destination: string;
  startingPoint: string;
  vehicle: string;
  tripType: TripType;
}) => api<{ id: string }>('/mileage', { method: 'POST', body: trip });
