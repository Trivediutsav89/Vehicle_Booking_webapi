import { createContext, useContext } from 'react';

export interface DarkModeContextType {
  darkMode: boolean;
  toggleDarkMode: () => void;
}

export const DarkModeContext = createContext<DarkModeContextType>({
  darkMode: false,
  toggleDarkMode: () => {},
});

export function useDarkMode(): DarkModeContextType {
  return useContext(DarkModeContext);
}
