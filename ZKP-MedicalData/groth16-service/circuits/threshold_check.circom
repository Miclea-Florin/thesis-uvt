pragma circom 2.0.0;

include "circomlib/circuits/comparators.circom";

template ThresholdCheck(n) {

    signal input value;

    signal input threshold;

    component lt = LessThan(n);
    lt.in[0] <== value;
    lt.in[1] <== threshold;

    lt.out === 1;
}

component main {public [threshold]} = ThresholdCheck(16);
