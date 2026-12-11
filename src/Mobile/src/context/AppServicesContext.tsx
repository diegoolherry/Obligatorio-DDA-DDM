import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { AuthenticationService } from '../services/Authentication/AuthenticationService';
import type { IAuthenticationService } from '../services/Authentication/IAuthenticationService';
import { ItinerarySearchService } from '../services/Itinerary/ItinerarySearchService';
import type { IItinerarySearchService } from '../services/Itinerary/IItinerarySearchService';
import type { ILocationService } from '../services/Location/ILocationService';
import { LocationService } from '../services/Location/LocationService';
import { PurchaseService } from '../services/Purchase/PurchaseService';
import type { IAbonosService } from '../services/Abonos/IAbonosService';
import { AbonosService } from '../services/Abonos/AbonosService';
import type { ITicketsService } from '../services/Tickets/ITicketsService';
import { TicketsService } from '../services/Tickets/TicketsService';
import { TicketsCache } from '../services/Tickets/TicketsCache';
import type { ITicketValidationService } from '../services/TicketValidation/ITicketValidationService';
import { TicketValidationService } from '../services/TicketValidation/TicketValidationService';

interface AppServices {
  authentication: IAuthenticationService;
  itineraries: IItinerarySearchService;
  purchase: PurchaseService;
  location: ILocationService;
  tickets: ITicketsService;
  ticketsCache: TicketsCache;
  abonos: IAbonosService;
  validation: ITicketValidationService;
  /** Grows on every login or logout so screens can reset session-bound state. */
  sessionEpoch: number;
  notifySessionChanged: () => void;
}

const AppServicesContext = createContext<AppServices | null>(null);

export function AppServicesProvider({ children }: { children: ReactNode }) {
  const [authentication] = useState<IAuthenticationService>(
    () => new AuthenticationService(process.env.EXPO_PUBLIC_API_URL),
  );
  const [itineraries] = useState<IItinerarySearchService>(
    () => new ItinerarySearchService(process.env.EXPO_PUBLIC_API_URL),
  );
  const [purchase] = useState(() => new PurchaseService(authentication));
  // The location service asks the session to send its requests: the token stays inside it.
  const [location] = useState<ILocationService>(() => new LocationService(authentication));
  const [tickets] = useState<ITicketsService>(() => new TicketsService(authentication));
  const [ticketsCache] = useState(() => new TicketsCache(AsyncStorage));
  const [abonos] = useState<IAbonosService>(() => new AbonosService(authentication));
  const [validation] = useState<ITicketValidationService>(() => new TicketValidationService(authentication));
  const [sessionEpoch, setSessionEpoch] = useState(0);
  // The in-memory session outlives tab switches and is discarded only when the app root unmounts.
  useEffect(() => () => authentication.discard(), [authentication]);
  const value: AppServices = {
    authentication, itineraries, purchase, location, tickets, ticketsCache, abonos, validation, sessionEpoch,
    notifySessionChanged: () => {
      void ticketsCache.clear(authentication.getIdentificadorUsuario());
      setSessionEpoch(epoch => epoch + 1);
    },
  };
  return <AppServicesContext.Provider value={value}>{children}</AppServicesContext.Provider>;
}

export function useAppServices(): AppServices {
  const services = useContext(AppServicesContext);
  if (!services) throw new Error('useAppServices must be used inside AppServicesProvider');
  return services;
}
