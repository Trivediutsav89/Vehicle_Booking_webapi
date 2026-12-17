import { useCallback, useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { userApi, vehicleApi, driverApi, bookingApi, paymentApi } from '../services/api';
import type { SearchContextType, SearchResult } from './SearchContext';
import { SearchContext } from './SearchContext';

export function SearchProvider({ children }: { children: ReactNode }) {
  const [searchTerm, setSearchTerm] = useState('');
  const [searchResults, setSearchResults] = useState<SearchResult[]>([]);
  const [isSearching, setIsSearching] = useState(false);
  const [showSearchResults, setShowSearchResults] = useState(false);

  const performSearch = useCallback(async () => {
    const term = searchTerm.trim().toLowerCase();
    if (!term) {
      setSearchResults([]);
      return;
    }
    setIsSearching(true);
    const results: SearchResult[] = [];
    try {
      const users = (await userApi.getAll()).data.filter(
        (u) => u.name.toLowerCase().includes(term) || u.email.toLowerCase().includes(term));
      users.forEach((user) => results.push({ type: 'user', id: user.userId, title: user.name, subtitle: user.email, data: user }));

      const vehicles = (await vehicleApi.getAll()).data.filter(
        (v) => v.model.toLowerCase().includes(term) || v.vehicleNumber.toLowerCase().includes(term) || v.type.toLowerCase().includes(term));
      vehicles.forEach((vehicle) => results.push({
        type: 'vehicle', id: vehicle.vehicleId, title: vehicle.model,
        subtitle: `${vehicle.vehicleNumber} - ${vehicle.type}`, data: vehicle
      }));

      const drivers = (await driverApi.getAll()).data.filter(
        (d) => d.name.toLowerCase().includes(term) || d.phone.toLowerCase().includes(term));
      drivers.forEach((driver) => results.push({ type: 'driver', id: driver.driverId, title: driver.name, subtitle: driver.phone, data: driver }));

      const bookings = (await bookingApi.getAll()).data.filter(
        (b) => b.bookingId.toString().includes(term) ||
          (b.user?.name?.toLowerCase().includes(term) ?? false) ||
          (b.vehicle?.model?.toLowerCase().includes(term) ?? false));
      bookings.forEach((booking) => results.push({
        type: 'booking', id: booking.bookingId, title: `Booking #${booking.bookingId}`,
        subtitle: `${booking.user?.name || 'Unknown'} - ${booking.vehicle?.model || 'Unknown Vehicle'}`, data: booking
      }));

      const payments = (await paymentApi.getAll()).data.filter(
        (p) => p.paymentId.toString().includes(term) || p.amount.toString().includes(term) || p.status.toLowerCase().includes(term));
      payments.forEach((payment) => results.push({
        type: 'payment', id: payment.paymentId, title: `Payment #${payment.paymentId}`,
        subtitle: `₹${payment.amount} - ${payment.status}`, data: payment
      }));
    } catch (error) {
      console.error('Search error:', error);
    } finally {
      setSearchResults(results);
      setIsSearching(false);
    }
  }, [searchTerm]);

  const clearSearch = useCallback(() => {
    setSearchTerm('');
    setSearchResults([]);
    setShowSearchResults(false);
  }, []);

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      if (searchTerm.trim()) void performSearch();
      else setSearchResults([]);
    }, 300);
    return () => window.clearTimeout(timeoutId);
  }, [searchTerm, performSearch]);

  const value: SearchContextType = {
    searchTerm, setSearchTerm, searchResults, isSearching,
    showSearchResults, setShowSearchResults, performSearch, clearSearch,
  };

  return <SearchContext.Provider value={value}>{children}</SearchContext.Provider>;
}
