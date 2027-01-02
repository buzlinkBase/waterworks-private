export interface BarangayDto { id: string; code: string; name: string; isActive: boolean; zoneCount: number }
export interface ZoneDto { id: string; barangayId: string; barangayName: string; code: string; name: string; isActive: boolean; routeCount: number; sortOrder: number }
export interface RouteDto { id: string; zoneId: string; zoneName: string; barangayId: string; barangayName: string; code: string; name: string; isActive: boolean; consumerCount: number; sortOrder: number }

export interface BarangayRequest { code: string; name: string; isActive: boolean }
/** `sortOrder` left out: a new one goes last, a saved one keeps its place. */
export interface ZoneRequest { barangayId: string; code: string; name: string; isActive: boolean; sortOrder?: number | null }
/** `sortOrder` left out: a new one goes last, a saved one keeps its place. */
export interface RouteRequest { zoneId: string; code: string; name: string; isActive: boolean; sortOrder?: number | null }

/** One consumer along a route. */
export interface RouteStop { id: string; accountNo: string; name: string; address?: string | null; meterNo?: string | null; state: string; sequence: number; latitude?: number | null; longitude?: number | null }
export interface RouteWalk { id: string; name: string; zoneName: string; barangayName: string; stops: RouteStop[] }
