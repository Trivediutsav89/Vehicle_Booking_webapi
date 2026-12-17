import { createContext, useContext } from 'react';
import type { User } from '../types';

export interface UserContextType {
  user: User | null;
  setUser: (user: User) => void;
}

export const UserContext = createContext<UserContextType>({ user: null, setUser: () => {} });

export function useUser(): UserContextType {
  return useContext(UserContext);
}
