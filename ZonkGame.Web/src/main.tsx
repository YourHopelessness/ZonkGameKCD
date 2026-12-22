import '@fontsource/alegreya-sans/cyrillic-500.css'
import '@fontsource/alegreya-sans/latin-500.css'
import '@fontsource/alegreya-sans/cyrillic-700.css'
import '@fontsource/alegreya-sans/latin-700.css'
import '@fontsource/caveat/cyrillic-500.css'
import '@fontsource/caveat/latin-500.css'
import '@fontsource/caveat/cyrillic-700.css'
import '@fontsource/caveat/latin-700.css'
import './style.css'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { App } from './App'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
