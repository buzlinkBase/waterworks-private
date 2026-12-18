export interface BarangayDto { id: string; code: string; name: string; isActive: boolean; zoneCount: number }
export interface ZoneDto { id: string; barangayId: string; barangayName: string; code: string; name: string; isActive: boolean; routeCount: number }
export interface RouteDto { id: string; zoneId: string; zoneName: string; barangayId: string; barangayName: string; code: string; name: string; isActive: boolean; consumerCount: number }

export interface BarangayRequest { code: string; name: string; isActive: boolean }
export interface ZoneRequest { barangayId: string; code: string; name: string; isActive: boolean }
export interface RouteRequest { zoneId: string; code: string; name: string; isActive: boolean }
