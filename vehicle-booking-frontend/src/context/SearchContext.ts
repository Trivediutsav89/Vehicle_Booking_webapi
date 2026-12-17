import { createContext, useContext } from 'react';
import type { User, Vehicle, Driver, Booking, Payment } from '../types';

export interface SearchResult {
  type: 'user' | 'vehicle' | 'driver' | 'booking' | 'payment';
  id: number;
  title: string;
  subtitle: string;
  data: User | Vehicle | Driver | Booking | Payment;
}

export interface SearchContextType {
  searchTerm: string;
  setSearchTerm: (term: string) => void;
  searchResults: SearchResult[];
  isSearching: boolean;
  showSearchResults: boolean;
  setShowSearchResults: (show: boolean) => void;
  performSearch: () => Promise<void>;
  clearSearch: () => void;
}

export const SearchContext = createContext<SearchContextType | undefined>(undefined);

export function useSearch(): SearchContextType {
  const context = useContext(SearchContext);
  if (!context) throw new Error('useSearch must be used within a SearchProvider');
  return context;
}
