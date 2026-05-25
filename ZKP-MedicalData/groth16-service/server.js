const express = require('express');
const snarkjs = require('snarkjs');
const fs      = require('fs');
const path    = require('path');

const BUILD_DIR = path.join(__dirname, 'build');
const WASM_PATH = path.join(BUILD_DIR, 'threshold_check_js', 'threshold_check.wasm');
const ZKEY_PATH = path.join(BUILD_DIR, 'threshold_check.zkey');
const VKEY_PATH = path.join(BUILD_DIR, 'verification_key.json');

for (const f of [WASM_PATH, ZKEY_PATH, VKEY_PATH]) {
    if (!fs.existsSync(f)) {
        console.error(`Missing artefact: ${f}`);
        console.error('Run the setup script first:  npm run setup  (or  powershell ./setup.ps1)');
        process.exit(1);
    }
}

const vKey = JSON.parse(fs.readFileSync(VKEY_PATH, 'utf8'));
console.log('✔ Verification key loaded');

const app = express();
app.use(express.json());

app.post('/prove', async (req, res) => {
    try {
        const { value, threshold } = req.body;

        if (typeof value !== 'number' || typeof threshold !== 'number') {
            return res.status(400).json({ error: 'value and threshold must be numbers' });
        }
        if (value < 0 || threshold < 0 || value >= 65536 || threshold >= 65536) {
            return res.status(400).json({ error: 'value and threshold must be in [0, 65535]' });
        }
        if (value >= threshold) {
            return res.status(400).json({ error: 'value must be strictly less than threshold' });
        }

        const { proof, publicSignals } = await snarkjs.groth16.fullProve(
            { value, threshold },
            WASM_PATH,
            ZKEY_PATH
        );

        res.json({ proof, publicSignals });
    } catch (err) {
        console.error('Prove error:', err);
        res.status(500).json({ error: err.message });
    }
});

app.post('/verify', async (req, res) => {
    try {
        const { proof, publicSignals } = req.body;

        if (!proof || !publicSignals) {
            return res.status(400).json({ error: 'proof and publicSignals are required' });
        }

        const valid = await snarkjs.groth16.verify(vKey, publicSignals, proof);
        res.json({ valid });
    } catch (err) {
        console.error('Verify error:', err);
        res.status(500).json({ error: err.message });
    }
});

app.get('/health', (_req, res) => {
    res.json({ status: 'ok', protocol: 'groth16', curve: 'bn128' });
});

const PORT = process.env.GROTH16_PORT || 3001;
app.listen(PORT, () => {
    console.log(`Groth16 snarkjs service listening on http://localhost:${PORT}`);
});
