import '@fontsource-variable/manrope';
import '@fontsource-variable/jetbrains-mono';
import { createRoot } from 'react-dom/client';
import App from './App';
import './styles.css';
import './styles-pages.css';
import './styles-responsive.css';
import './styles-v2.css';
import './styles-nebula.css';

createRoot(document.getElementById('root')!).render(<App />);
